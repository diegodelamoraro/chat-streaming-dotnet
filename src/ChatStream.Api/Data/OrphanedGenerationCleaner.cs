using Microsoft.EntityFrameworkCore;

namespace ChatStream.Api.Data;

/// <summary>
/// Si el proceso se cae mientras se genera una respuesta, el mensaje queda en estado "Generating"
/// y bloquearía la conversación (índice único parcial). Al arrancar, los mensajes en ese estado
/// con más de <see cref="MaxAge"/> pasan a "Error" (design.md, decisión 4).
/// </summary>
public sealed class OrphanedGenerationCleaner(AppDbContext db, TimeProvider time, ILogger<OrphanedGenerationCleaner> logger)
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(10);

    public async Task<int> CleanAsync(CancellationToken ct = default)
    {
        var limit = time.GetUtcNow() - MaxAge;

        var updated = await db.Messages
            .Where(m => m.Status == MessageStatus.Generating && m.CreatedAt < limit)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, MessageStatus.Error), ct);

        if (updated > 0)
            logger.LogWarning("Marcados como error {Count} mensajes huérfanos en estado Generating", updated);

        return updated;
    }
}

/// <summary>Ejecuta la limpieza una vez al arrancar la aplicación.</summary>
public sealed class OrphanedGenerationCleanupService(IServiceScopeFactory scopes) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var cleaner = scope.ServiceProvider.GetRequiredService<OrphanedGenerationCleaner>();
        await cleaner.CleanAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
