using System.Linq.Expressions;
using ChatStream.Api.Data;

namespace ChatStream.Api.Features.Conversations;

public sealed record CreateConversationRequest(string? Title, string? ModelId);

/// <summary>Cambios parciales: se aplica cada campo que venga informado.</summary>
public sealed record UpdateConversationRequest(string? Title, string? ModelId);

/// <summary>
/// Resumen de una conversación. Los tokens y el coste son la suma de sus respuestas; las de consumo
/// desconocido (null) no suman (spec <c>usage-tracking</c>: coste acumulado por conversación).
/// </summary>
public sealed record ConversationDto(
    Guid Id,
    string Title,
    bool TitleIsCustom,
    string ModelId,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastActivityAt,
    long InputTokens,
    long OutputTokens,
    decimal CostUsd)
{
    /// <summary>Proyección traducible a SQL: los totales se calculan con SUM sobre los mensajes, sin contadores.</summary>
    public static readonly Expression<Func<Conversation, ConversationDto>> Projection = c => new ConversationDto(
        c.Id,
        c.Title,
        c.TitleIsCustom,
        c.ModelId,
        c.CreatedAt,
        c.LastActivityAt,
        c.Messages.Sum(m => (long?)m.InputTokens) ?? 0L,
        c.Messages.Sum(m => (long?)m.OutputTokens) ?? 0L,
        c.Messages.Sum(m => m.CostUsd) ?? 0m);
}

public sealed record ConversationPage(IReadOnlyList<ConversationDto> Items, int Page, int PageSize, bool HasMore);

public sealed record MessageDto(
    Guid Id,
    MessageRole Role,
    string Content,
    MessageStatus Status,
    DateTimeOffset CreatedAt,
    string? ModelId,
    int? InputTokens,
    int? OutputTokens,
    decimal? CostUsd);

public sealed record ConversationDetailDto(ConversationDto Conversation, IReadOnlyList<MessageDto> Messages);
