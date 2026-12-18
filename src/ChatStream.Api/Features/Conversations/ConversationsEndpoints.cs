using System.Security.Claims;
using ChatStream.Api.Data;
using ChatStream.Api.Features.Auth;
using ChatStream.Api.Features.Llm;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ChatStream.Api.Features.Conversations;

/// <summary>
/// Spec <c>chat-conversations</c>. Todas las consultas filtran por el usuario del token:
/// una conversación de otro usuario "no existe" y responde 404 (aislamiento).
/// </summary>
public static class ConversationsEndpoints
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 50;
    public const int MaxPage = 1_000_000;
    public const int MaxTitleLength = 100;

    public static IEndpointRouteBuilder MapConversationsEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/conversations").WithTags("Conversations");

        group.MapPost("", CreateAsync);
        group.MapGet("", ListAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapPatch("/{id:guid}", UpdateAsync);
        group.MapDelete("/{id:guid}", DeleteAsync);

        return routes;
    }

    private static async Task<Results<Created<ConversationDto>, ValidationProblem>> CreateAsync(
        CreateConversationRequest? request,
        ClaimsPrincipal user,
        AppDbContext db,
        LlmCatalog catalog,
        TimeProvider time,
        CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();

        var title = Conversation.DefaultTitle;
        var titleIsCustom = false;
        if (request?.Title is not null)
        {
            if (TryNormalizeTitle(request.Title, out var normalized))
            {
                title = normalized;
                titleIsCustom = true;
            }
            else
            {
                errors["title"] = [InvalidTitleMessage];
            }
        }

        var model = catalog.Default;
        if (request?.ModelId is not null)
        {
            if (catalog.Find(request.ModelId) is { } found)
                model = found;
            else
                errors["modelId"] = [ModelNotAvailableMessage];
        }

        if (errors.Count > 0)
            return TypedResults.ValidationProblem(errors);

        var now = time.GetUtcNow();
        var conversation = new Conversation
        {
            UserId = user.GetUserId(),
            Title = title,
            TitleIsCustom = titleIsCustom,
            ModelId = model.Id,
            CreatedAt = now,
            LastActivityAt = now,
        };
        db.Conversations.Add(conversation);
        await db.SaveChangesAsync(ct);

        var dto = new ConversationDto(
            conversation.Id, conversation.Title, conversation.TitleIsCustom, conversation.ModelId,
            conversation.CreatedAt, conversation.LastActivityAt, InputTokens: 0, OutputTokens: 0, CostUsd: 0m);
        return TypedResults.Created($"/api/conversations/{conversation.Id}", dto);
    }

    private static async Task<Results<Ok<ConversationPage>, ValidationProblem>> ListAsync(
        ClaimsPrincipal user,
        AppDbContext db,
        CancellationToken ct,
        int page = 1,
        int pageSize = DefaultPageSize)
    {
        var errors = new Dictionary<string, string[]>();
        if (page is < 1 or > MaxPage)
            errors["page"] = [$"La página debe estar entre 1 y {MaxPage}."];
        if (pageSize is < 1 or > MaxPageSize)
            errors["pageSize"] = [$"El tamaño de página debe estar entre 1 y {MaxPageSize}."];
        if (errors.Count > 0)
            return TypedResults.ValidationProblem(errors);

        var userId = user.GetUserId();

        // Se pide un elemento de más para saber si hay otra página sin hacer un COUNT.
        var items = await db.Conversations
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.LastActivityAt)
            .ThenByDescending(c => c.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize + 1)
            .Select(ConversationDto.Projection)
            .ToListAsync(ct);

        var hasMore = items.Count > pageSize;
        if (hasMore)
            items.RemoveAt(items.Count - 1);

        return TypedResults.Ok(new ConversationPage(items, page, pageSize, hasMore));
    }

    private static async Task<Results<Ok<ConversationDetailDto>, NotFound>> GetAsync(
        Guid id,
        ClaimsPrincipal user,
        AppDbContext db,
        CancellationToken ct)
    {
        var userId = user.GetUserId();

        var conversation = await db.Conversations
            .Where(c => c.Id == id && c.UserId == userId)
            .Select(ConversationDto.Projection)
            .SingleOrDefaultAsync(ct);
        if (conversation is null)
            return TypedResults.NotFound();

        // Orden cronológico; el Id (Guid v7, ordenado por tiempo) desempata mensajes del mismo instante.
        var messages = await db.Messages
            .Where(m => m.ConversationId == id)
            .OrderBy(m => m.CreatedAt)
            .ThenBy(m => m.Id)
            .Select(m => new MessageDto(
                m.Id, m.Role, m.Content, m.Status, m.CreatedAt,
                m.ModelId, m.InputTokens, m.OutputTokens, m.CostUsd))
            .ToListAsync(ct);

        return TypedResults.Ok(new ConversationDetailDto(conversation, messages));
    }

    private static async Task<Results<Ok<ConversationDto>, NotFound, ValidationProblem>> UpdateAsync(
        Guid id,
        UpdateConversationRequest? request,
        ClaimsPrincipal user,
        AppDbContext db,
        LlmCatalog catalog,
        CancellationToken ct)
    {
        var userId = user.GetUserId();
        var conversation = await db.Conversations.SingleOrDefaultAsync(c => c.Id == id && c.UserId == userId, ct);
        if (conversation is null)
            return TypedResults.NotFound();

        var errors = new Dictionary<string, string[]>();
        if (request?.Title is null && request?.ModelId is null)
            errors[""] = ["Indica un título o un modelo."];

        string? title = null;
        if (request?.Title is not null && !TryNormalizeTitle(request.Title, out title))
            errors["title"] = [InvalidTitleMessage];

        LlmModel? model = null;
        if (request?.ModelId is not null && (model = catalog.Find(request.ModelId)) is null)
            errors["modelId"] = [ModelNotAvailableMessage];

        if (errors.Count > 0)
            return TypedResults.ValidationProblem(errors);

        if (title is not null)
        {
            conversation.Title = title;
            conversation.TitleIsCustom = true;
        }
        if (model is not null)
            conversation.ModelId = model.Id;

        await db.SaveChangesAsync(ct);

        var dto = await db.Conversations
            .Where(c => c.Id == id)
            .Select(ConversationDto.Projection)
            .SingleAsync(ct);
        return TypedResults.Ok(dto);
    }

    private static async Task<Results<NoContent, NotFound>> DeleteAsync(
        Guid id,
        ClaimsPrincipal user,
        AppDbContext db,
        CancellationToken ct)
    {
        var userId = user.GetUserId();

        // Los mensajes (y con ellos sus datos de consumo) se borran por la cascada de la clave foránea.
        var deleted = await db.Conversations
            .Where(c => c.Id == id && c.UserId == userId)
            .ExecuteDeleteAsync(ct);

        return deleted == 0 ? TypedResults.NotFound() : TypedResults.NoContent();
    }

    private const string InvalidTitleMessage = "El título debe tener entre 1 y 100 caracteres.";
    private const string ModelNotAvailableMessage = "El modelo indicado no está disponible.";

    /// <summary>Recorta espacios en los extremos y comprueba la longitud (1–100).</summary>
    public static bool TryNormalizeTitle(string raw, out string title)
    {
        title = raw.Trim();
        return title.Length is >= 1 and <= MaxTitleLength;
    }
}
