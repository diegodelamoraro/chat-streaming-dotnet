using ChatStream.Api.Data;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// PostgreSQL: Aspire inyecta la cadena de conexión "chatstream" y añade health check, reintentos y trazas.
builder.AddNpgsqlDbContext<AppDbContext>("chatstream");

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<OrphanedGenerationCleaner>();
builder.Services.AddHostedService<OrphanedGenerationCleanupService>();

builder.Services.AddProblemDetails();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapDefaultEndpoints();

await app.MigrateDatabaseIfEnabledAsync();

app.Run();

/// <summary>Expuesto para WebApplicationFactory en los tests de integración.</summary>
public partial class Program;
