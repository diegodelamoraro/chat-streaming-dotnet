var builder = DistributedApplication.CreateBuilder(args);

// PostgreSQL. En local corre como contenedor (con pgvector, que se reutilizará en el proyecto 2 - RAG);
// al publicar se convierte en Azure Database for PostgreSQL Flexible Server con autenticación Entra ID:
// la API se conecta con su identidad administrada, sin contraseña (design.md, decisión 14).
var postgres = builder.AddAzurePostgresFlexibleServer("postgres")
    .RunAsContainer(container => container
        .WithImage("pgvector/pgvector", "pg17")
        .WithDataVolume("chatstream-pgdata")
        .WithLifetime(ContainerLifetime.Persistent));

var database = postgres.AddDatabase("chatstream");

var api = builder.AddDotnetProject("api", "../ChatStream.Api/ChatStream.Api.csproj")
    .WithReference(database)
    .WaitFor(database)
    .WithExternalHttpEndpoints();

if (builder.ExecutionContext.IsPublishMode)
{
    // Azure Container Apps con Log Analytics (lo crea el entorno). La API sirve también el build de React
    // (tarea 9.8): la imagen se genera en Release, que ejecuta el build del frontend.
    builder.AddAzureContainerAppEnvironment("aca");

    // La clave de Claude solo existe en Key Vault. azd la pide al aprovisionar (parámetro secreto) y el
    // Container App la lee con su identidad administrada como referencia a Key Vault.
    var claudeApiKey = builder.AddParameter("claude-api-key", secret: true);
    var keyVault = builder.AddAzureKeyVault("keyvault");
    keyVault.AddSecret("claude-api-key-secret", "claude-api-key", claudeApiKey);

    api.WithEnvironment("Llm__Providers__Claude__ApiKey", keyVault.GetSecret("claude-api-key"))
        // Migraciones al arrancar (en Development ya están activadas por defecto).
        .WithEnvironment("Database__MigrateOnStartup", "true")
        // Container Apps termina TLS en su ingress: con esto la API ve el esquema https original
        // (necesario para HSTS y para las URLs que genera).
        .WithEnvironment("ASPNETCORE_FORWARDEDHEADERS_ENABLED", "true");

    // Alerta de presupuesto mensual del grupo de recursos (tarea 10.4).
    builder.AddBicepTemplate("budget", "infra/budget.bicep")
        .WithParameter("amount", builder.AddParameter("budget-amount-usd", "20", publishValueAsDefault: true))
        .WithParameter("contactEmail", builder.AddParameter("budget-alert-email"));
}
else
{
    // En local, Vite sirve el frontend y reenvía /api a la API.
    builder.AddViteApp("web", "../../web")
        .WithReference(api)
        .WaitFor(api)
        .WithExternalHttpEndpoints();
}

builder.Build().Run();
