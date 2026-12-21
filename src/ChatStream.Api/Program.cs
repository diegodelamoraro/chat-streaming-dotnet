using System.Text.Json;
using System.Text.Json.Serialization;
using ChatStream.Api.Data;
using ChatStream.Api.Features.Auth;
using ChatStream.Api.Features.Conversations;
using ChatStream.Api.Features.Frontend;
using ChatStream.Api.Features.Llm;
using ChatStream.Api.Features.Messages;
using ChatStream.Api.Features.Titles;
using ChatStream.Api.Features.Usage;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// PostgreSQL: Aspire inyecta la cadena de conexión "chatstream" y añade health check, reintentos y trazas.
// Variante Azure: en Azure se autentica con la identidad administrada (Entra ID); en local, con la
// contraseña de la cadena de conexión del contenedor.
builder.AddAzureNpgsqlDbContext<AppDbContext>("chatstream");

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<OrphanedGenerationCleaner>();
builder.Services.AddHostedService<OrphanedGenerationCleanupService>();

// Identity + tokens bearer. Todo endpoint exige autenticación salvo los marcados como anónimos.
builder.AddChatStreamAuth();

// Catálogo de modelos e IChatClient por modelo (Claude, Azure OpenAI, OpenAI, Ollama).
builder.AddLlm();

// Título automático en segundo plano (design.md, decisión 10).
builder.Services.AddSingleton<TitleQueue>();
builder.Services.AddScoped<TitleGenerator>();
builder.Services.AddHostedService<TitleGenerationService>();

builder.Services.AddProblemDetails();

// Enums como texto en camelCase ("completed", "assistant") en lugar de números.
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

var app = builder.Build();

// En Development, Minimal APIs lanza BadHttpRequestException ante un cuerpo ilegible (JSON inválido):
// se responde con su código (400) en lugar de 500, igual que en producción.
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();

// HSTS fuera de desarrollo (tarea 10.4). En Azure, Container Apps termina TLS y reenvía X-Forwarded-Proto
// (ASPNETCORE_FORWARDEDHEADERS_ENABLED lo activa en el AppHost), así que la API ve las peticiones como https.
if (!app.Environment.IsDevelopment())
    app.UseHsts();

// Build de React (producción): público, por eso va antes de la autenticación.
app.UseFrontend();

app.UseAuthentication();
app.UseAuthorization();

app.MapDefaultEndpoints();
app.MapAuthEndpoints();
app.MapModelsEndpoints();
app.MapConversationsEndpoints();
app.MapMessagesEndpoints();
app.MapUsageEndpoints();

await app.MigrateDatabaseIfEnabledAsync();

app.Run();

/// <summary>Expuesto para WebApplicationFactory en los tests de integración.</summary>
public partial class Program;
