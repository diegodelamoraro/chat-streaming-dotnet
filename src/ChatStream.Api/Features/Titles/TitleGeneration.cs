using System.Text.RegularExpressions;
using System.Threading.Channels;
using ChatStream.Api.Data;
using ChatStream.Api.Features.Llm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;

namespace ChatStream.Api.Features.Titles;

/// <summary>
/// Cola de conversaciones pendientes de título (design.md, decisión 10). Encolar no espera a nada:
/// el título no retrasa la respuesta. Si la cola está llena se descarta y la conversación conserva su título.
/// </summary>
public sealed class TitleQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateBounded<Guid>(new BoundedChannelOptions(1_000)
    {
        FullMode = BoundedChannelFullMode.DropWrite,
        SingleReader = true,
    });

    public bool TryEnqueue(Guid conversationId) => _channel.Writer.TryWrite(conversationId);

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}

/// <summary>Procesa la cola: pide un título corto al modelo por defecto y, si falla, usa el primer mensaje truncado.</summary>
public sealed class TitleGenerationService(TitleQueue queue, IServiceScopeFactory scopes, ILogger<TitleGenerationService> logger)
    : BackgroundService
{
    public static readonly TimeSpan ModelTimeout = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var conversationId in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var generator = scope.ServiceProvider.GetRequiredService<TitleGenerator>();
                await generator.GenerateAsync(conversationId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // Un fallo con una conversación no debe detener el servicio.
                logger.LogError(ex, "No se pudo asignar el título de la conversación {ConversationId}", conversationId);
            }
        }
    }
}

public sealed partial class TitleGenerator(AppDbContext db, LlmCatalog catalog, ILogger<TitleGenerator> logger)
{
    public const int MaxLength = 60;

    /// <summary>Se limita lo que se envía al modelo: para un título basta el principio del mensaje.</summary>
    private const int MaxPromptChars = 2_000;

    private const string Instructions =
        "Genera un título breve (máximo 6 palabras) para una conversación que empieza con el mensaje del usuario. " +
        "Escríbelo en el idioma de ese mensaje. Responde solo con el título, sin comillas ni punto final.";

    public async Task GenerateAsync(Guid conversationId, CancellationToken ct)
    {
        var firstUserMessage = await db.Messages
            .Where(m => m.ConversationId == conversationId && m.Role == MessageRole.User)
            .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id)
            .Select(m => m.Content)
            .FirstOrDefaultAsync(ct);
        if (firstUserMessage is null)
            return; // La conversación se eliminó entretanto.

        var title = await AskModelAsync(firstUserMessage, ct) ?? Truncate(firstUserMessage);

        // Solo si sigue con el título por defecto: el usuario pudo renombrarla mientras tanto.
        await db.Conversations
            .Where(c => c.Id == conversationId && !c.TitleIsCustom && c.Title == Conversation.DefaultTitle)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Title, title), ct);
    }

    private async Task<string?> AskModelAsync(string firstUserMessage, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TitleGenerationService.ModelTimeout);
        try
        {
            var model = catalog.Default;
            var prompt = firstUserMessage.Length > MaxPromptChars ? firstUserMessage[..MaxPromptChars] : firstUserMessage;
            var response = await catalog.GetClient(model).GetResponseAsync(
                [new ChatMessage(ChatRole.System, Instructions), new ChatMessage(ChatRole.User, prompt)],
                new ChatOptions { MaxOutputTokens = 200 },
                timeout.Token);

            var title = Normalize(response.Text);
            return string.IsNullOrEmpty(title) ? null : title;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "El modelo no generó el título; se usa el primer mensaje truncado");
            return null;
        }
    }

    /// <summary>Primera línea con texto, sin comillas, almohadillas ni punto final, y como máximo 60 caracteres.</summary>
    public static string Normalize(string? modelText)
    {
        var line = (modelText ?? "")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault() ?? "";
        line = line.TrimStart('#', ' ');
        if (line.StartsWith("Título:", StringComparison.OrdinalIgnoreCase))
            line = line["Título:".Length..];

        // Comillas, negritas y punto final pueden venir anidados ("«Título».", "**"Título"**"): se quitan hasta que no cambie.
        string previous;
        do
        {
            previous = line;
            line = line.Trim(Decorations).TrimEnd('.');
        }
        while (line != previous);

        return Truncate(line);
    }

    private static readonly char[] Decorations = ['"', '\'', '«', '»', '“', '”', '*', ' '];

    /// <summary>Une los espacios y, si pasa de 60 caracteres, corta en una palabra y añade "…".</summary>
    public static string Truncate(string text)
    {
        var collapsed = Whitespace().Replace(text, " ").Trim();
        if (collapsed.Length <= MaxLength)
            return collapsed;

        var cut = collapsed[..(MaxLength - 1)];
        var lastSpace = cut.LastIndexOf(' ');
        if (lastSpace >= MaxLength / 2)
            cut = cut[..lastSpace];
        return cut.TrimEnd() + "…";
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
