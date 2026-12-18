using System.Security.Claims;
using ChatStream.Api.Data;
using ChatStream.Api.Features.Auth;
using Microsoft.EntityFrameworkCore;

namespace ChatStream.Api.Features.Usage;

/// <summary>Consumo de un periodo. Las respuestas de consumo desconocido cuentan como respuesta pero no suman tokens ni coste.</summary>
public sealed record UsagePeriod(int Responses, long InputTokens, long OutputTokens, decimal CostUsd)
{
    public static readonly UsagePeriod Empty = new(0, 0, 0, 0m);
}

/// <summary>
/// <c>MonthStart</c> es el inicio del mes en curso en UTC: el total mensual cuenta las respuestas desde ese instante.
/// </summary>
public sealed record UsageSummary(UsagePeriod Total, UsagePeriod CurrentMonth, DateTimeOffset MonthStart);

public static class UsageEndpoints
{
    /// <summary>GET /api/usage — spec <c>usage-tracking</c>: Resumen de consumo del usuario (solo sus conversaciones).</summary>
    public static IEndpointRouteBuilder MapUsageEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/usage", async (ClaimsPrincipal user, AppDbContext db, TimeProvider time, CancellationToken ct) =>
        {
            var userId = user.GetUserId();
            var now = time.GetUtcNow();
            var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);

            // Respuestas del asistente ya terminadas (las que están generándose aún no tienen consumo).
            var responses = db.Messages.Where(m =>
                m.Role == MessageRole.Assistant
                && m.Status != MessageStatus.Generating
                && m.Conversation!.UserId == userId);

            var total = await SummarizeAsync(responses, ct);
            var month = await SummarizeAsync(responses.Where(m => m.CreatedAt >= monthStart), ct);

            return TypedResults.Ok(new UsageSummary(total, month, monthStart));
        })
        .WithTags("Usage");

        return routes;
    }

    private static async Task<UsagePeriod> SummarizeAsync(IQueryable<Message> messages, CancellationToken ct) =>
        await messages
            .GroupBy(_ => 1)
            .Select(g => new UsagePeriod(
                g.Count(),
                g.Sum(m => (long?)m.InputTokens) ?? 0L,
                g.Sum(m => (long?)m.OutputTokens) ?? 0L,
                g.Sum(m => m.CostUsd) ?? 0m))
            .SingleOrDefaultAsync(ct)
        ?? UsagePeriod.Empty;
}
