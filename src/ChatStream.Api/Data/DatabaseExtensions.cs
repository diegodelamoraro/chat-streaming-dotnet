using Microsoft.EntityFrameworkCore;

namespace ChatStream.Api.Data;

public static class DatabaseExtensions
{
    /// <summary>
    /// Aplica las migraciones pendientes. Se activa con "Database:MigrateOnStartup"
    /// (por defecto solo en Development; en Azure se activa en la configuración del despliegue).
    /// </summary>
    public static async Task MigrateDatabaseIfEnabledAsync(this WebApplication app)
    {
        var enabled = app.Configuration.GetValue("Database:MigrateOnStartup", app.Environment.IsDevelopment());
        if (!enabled)
            return;

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
    }
}
