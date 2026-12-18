using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using ChatStream.Api.Data;
using ChatStream.Api.Features.Auth;
using ChatStream.Api.Features.Llm;
using ChatStream.Api.Features.Titles;
using ChatStream.Api.Features.Usage;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Npgsql;

namespace ChatStream.Api.Features.Messages;

public sealed record SendMessageRequest(string? Content);

/// <summary>Evento SSE <c>delta</c>: fragmento de texto.</summary>
public sealed record DeltaEvent(string Text);

/// <summary>Evento SSE <c>done</c>. <c>Status</c>: completed / truncated / rejected. Tokens y coste null = desconocido.</summary>
public sealed record DoneEvent(Guid MessageId, string Status, int? InputTokens, int? OutputTokens, decimal? CostUsd);

/// <summary>Evento SSE <c>error</c> con un mensaje apto para el usuario.</summary>
public sealed record ErrorEvent(Guid MessageId, string Message);

/// <summary>
/// <c>POST /api/conversations/{id}/messages</c> (spec <c>chat-streaming</c>, design.md decisiones 3, 4, 5 y 7).
/// Valida todo antes de abrir el flujo: los errores previos son respuestas HTTP normales (400/404/409).
/// </summary>
public static class MessagesEndpoints
{
    public const int MaxContentLength = 8_000;

    public static IEndpointRouteBuilder MapMessagesEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/api/conversations/{id:guid}/messages", SendAsync)
            .WithTags("Messages");
        return routes;
    }

    private static async Task<Results<ServerSentEventsResult<object>, NotFound, ValidationProblem, ProblemHttpResult>> SendAsync(
        Guid id,
        SendMessageRequest? request,
        ClaimsPrincipal user,
        AppDbContext db,
        LlmCatalog catalog,
        TimeProvider time,
        TitleQueue titles,
        HttpContext http,
        ILoggerFactory loggers,
        CancellationToken ct)
    {
        // 1. Propiedad: una conversación ajena "no existe".
        var userId = user.GetUserId();
        var conversation = await db.Conversations.SingleOrDefaultAsync(c => c.Id == id && c.UserId == userId, ct);
        if (conversation is null)
            return TypedResults.NotFound();

        // 2. Longitud: sin llamar al modelo ni guardar nada.
        var content = request?.Content?.Trim();
        if (string.IsNullOrEmpty(content) || content.Length > MaxContentLength)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["content"] = [$"El mensaje debe tener entre 1 y {MaxContentLength} caracteres."],
            });
        }

        // Título automático tras la primera respuesta completada, salvo que el usuario ya haya puesto uno.
        var needsTitle = !conversation.TitleIsCustom && conversation.Title == Conversation.DefaultTitle;

        // Si el modelo de la conversación ya no está habilitado, se usa el modelo por defecto.
        var model = catalog.Find(conversation.ModelId) ?? catalog.Default;

        // 3. Contexto: se lee antes de guardar el mensaje nuevo, que se añade al final.
        var chatMessages = await BuildContextAsync(db, catalog, id, content, ct);

        // 4. Mensaje del usuario + respuesta en "generating" en una sola transacción. El índice único
        //    parcial impide una segunda respuesta en curso aunque haya varias réplicas → 409.
        var now = time.GetUtcNow();
        var userMessage = new Message
        {
            ConversationId = id,
            Role = MessageRole.User,
            Content = content,
            Status = MessageStatus.Completed,
            CreatedAt = now,
        };
        var assistantMessage = new Message
        {
            ConversationId = id,
            Role = MessageRole.Assistant,
            Status = MessageStatus.Generating,
            ModelId = model.Id,
            // 1 µs después (precisión de PostgreSQL) para que el orden cronológico sea siempre pregunta → respuesta.
            CreatedAt = now.AddTicks(TimeSpan.TicksPerMicrosecond),
        };
        conversation.LastActivityAt = now;
        db.Messages.AddRange(userMessage, assistantMessage);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: AppDbContext.OneGeneratingPerConversationIndex,
        })
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Ya hay una respuesta en curso",
                detail: "Espera a que termine la respuesta actual o detenla antes de enviar otro mensaje.");
        }

        // 5. Flujo SSE. Los proxies como nginx no deben almacenar la respuesta en búfer.
        http.Response.Headers["X-Accel-Buffering"] = "no";

        var generation = new Generation(
            catalog.GetClient(model),
            model,
            chatMessages,
            new ChatOptions { MaxOutputTokens = catalog.MaxOutputTokens },
            assistantMessage.Id,
            id,
            db,
            time,
            needsTitle ? titles : null,
            loggers.CreateLogger(typeof(MessagesEndpoints)));

        return TypedResults.ServerSentEvents(generation.StreamAsync(ct));
    }

    /// <summary>
    /// Instrucciones del sistema + los <c>MaxHistoryMessages</c> mensajes válidos más recientes
    /// (completados o truncados) en orden cronológico + el mensaje nuevo (design.md, decisión 7).
    /// </summary>
    public static async Task<List<ChatMessage>> BuildContextAsync(
        AppDbContext db, LlmCatalog catalog, Guid conversationId, string newUserMessage, CancellationToken ct)
    {
        var history = await db.Messages
            .Where(m => m.ConversationId == conversationId
                        && (m.Status == MessageStatus.Completed || m.Status == MessageStatus.Truncated))
            .OrderByDescending(m => m.CreatedAt)
            .ThenByDescending(m => m.Id)
            .Take(catalog.MaxHistoryMessages)
            .Select(m => new { m.Role, m.Content })
            .ToListAsync(ct);
        history.Reverse();

        var messages = new List<ChatMessage>(history.Count + 2) { new(ChatRole.System, catalog.SystemPrompt) };
        messages.AddRange(history.Select(m =>
            new ChatMessage(m.Role == MessageRole.User ? ChatRole.User : ChatRole.Assistant, m.Content)));
        messages.Add(new ChatMessage(ChatRole.User, newUserMessage));
        return messages;
    }

    private sealed class Generation(
        IChatClient client,
        LlmModel model,
        List<ChatMessage> messages,
        ChatOptions options,
        Guid assistantMessageId,
        Guid conversationId,
        AppDbContext db,
        TimeProvider time,
        TitleQueue? titles,
        ILogger logger)
    {
        /// <summary>
        /// Emite <c>delta</c>* y luego <c>done</c> o <c>error</c>. Si el cliente aborta, el token cancela la
        /// llamada al proveedor (deja de generar) y el bloque <c>finally</c> guarda el parcial como "cancelled"
        /// con un token no cancelado, para que no se pierda (design.md, decisión 5).
        /// </summary>
        public async IAsyncEnumerable<SseItem<object>> StreamAsync([EnumeratorCancellation] CancellationToken aborted)
        {
            var text = new StringBuilder();
            ChatFinishReason? finishReason = null;
            UsageDetails? usage = null;
            Exception? failure = null;
            var saved = false;

            var stream = client.GetStreamingResponseAsync(messages, options, aborted).GetAsyncEnumerator(aborted);
            try
            {
                while (true)
                {
                    // No se puede usar yield dentro de un try con catch: se captura aquí y se emite fuera.
                    try
                    {
                        if (!await stream.MoveNextAsync())
                            break;
                    }
                    catch (OperationCanceledException) when (aborted.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                        break;
                    }

                    var update = stream.Current;
                    finishReason = update.FinishReason ?? finishReason;

                    // Convención de Microsoft.Extensions.AI: el uso total es la suma de los UsageContent del flujo.
                    foreach (var content in update.Contents.OfType<UsageContent>())
                        (usage ??= new UsageDetails()).Add(content.Details);

                    var chunk = update.Text;
                    if (!string.IsNullOrEmpty(chunk))
                    {
                        text.Append(chunk);
                        yield return new SseItem<object>(new DeltaEvent(chunk), "delta");
                    }
                }

                if (aborted.IsCancellationRequested)
                    yield break; // El finally lo guarda como cancelado.

                if (failure is not null)
                {
                    // Solo tipo y mensaje técnico al log; nunca el contenido de la conversación.
                    logger.LogWarning(failure, "Fallo del proveedor de IA en el mensaje {MessageId}", assistantMessageId);
                    await SaveAsync(MessageStatus.Error, text.ToString(), Consumption.Unknown);
                    saved = true;
                    yield return new SseItem<object>(
                        new ErrorEvent(assistantMessageId, ProviderErrors.UserMessageFor(failure)), "error");
                    yield break;
                }

                var status = ProviderErrors.StatusFor(finishReason);
                var consumption = Consumption.From(usage, model);
                await SaveAsync(status, text.ToString(), consumption);
                saved = true;
                if (status == MessageStatus.Completed)
                    titles?.TryEnqueue(conversationId);
                yield return new SseItem<object>(
                    new DoneEvent(assistantMessageId, JsonNamingPolicy.CamelCase.ConvertName(status.ToString()),
                        consumption.InputTokens, consumption.OutputTokens, consumption.CostUsd),
                    "done");
            }
            finally
            {
                await stream.DisposeAsync();

                if (!saved)
                {
                    try
                    {
                        await SaveAsync(MessageStatus.Cancelled, text.ToString(), Consumption.Unknown);
                    }
                    catch (Exception ex)
                    {
                        // Queda en "generating"; la limpieza de huérfanos lo pasará a error.
                        logger.LogError(ex, "No se pudo guardar el mensaje cancelado {MessageId}", assistantMessageId);
                    }
                }
            }
        }

        private async Task SaveAsync(MessageStatus status, string content, Consumption consumption)
        {
            await db.Messages
                .Where(m => m.Id == assistantMessageId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(m => m.Status, status)
                    .SetProperty(m => m.Content, content)
                    .SetProperty(m => m.InputTokens, consumption.InputTokens)
                    .SetProperty(m => m.OutputTokens, consumption.OutputTokens)
                    .SetProperty(m => m.CostUsd, consumption.CostUsd), CancellationToken.None);

            var now = time.GetUtcNow();
            await db.Conversations
                .Where(c => c.Id == conversationId)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.LastActivityAt, now), CancellationToken.None);
        }
    }

    /// <summary>
    /// Consumo de una respuesta (spec <c>usage-tracking</c>, design.md decisión 8). En una respuesta cancelada o con
    /// error el proveedor no informa del total (como mucho de una parte), así que se guarda como desconocido (null).
    /// </summary>
    private sealed record Consumption(int? InputTokens, int? OutputTokens, decimal? CostUsd)
    {
        public static readonly Consumption Unknown = new(null, null, null);

        public static Consumption From(UsageDetails? usage, LlmModel model)
        {
            var input = ToInt(usage?.InputTokenCount);
            var output = ToInt(usage?.OutputTokenCount);
            return new Consumption(input, output, CostCalculator.Calculate(input, output, model));
        }

        private static int? ToInt(long? value) => value is { } v ? checked((int)v) : null;
    }
}
