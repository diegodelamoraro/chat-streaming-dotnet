using ChatStream.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace ChatStream.Api.Tests.Infrastructure;

/// <summary>
/// Levanta la API completa contra un PostgreSQL real (Testcontainers) y sustituye
/// el cliente de IA por <see cref="FakeChatClient"/>. Se comparte entre todos los tests
/// de la colección "api" para arrancar el contenedor una sola vez.
/// </summary>
public sealed class ChatStreamApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("pgvector/pgvector:pg17").Build();

    /// <summary>Modelos del catálogo de test. Los de Claude del appsettings.json se deshabilitan.</summary>
    public const string DefaultModelId = "test-default";
    public const string OtherModelId = "test-other";
    public const string DisabledModelId = "claude-opus";

    public FakeChatClient ChatClient { get; } = new();

    public async Task InitializeAsync() => await _postgres.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:chatstream", _postgres.GetConnectionString());
        builder.UseSetting("Database:MigrateOnStartup", "true");

        // Catálogo sin secretos: modelos de Ollama ficticios (solo piden endpoint) servidos por el cliente falso.
        builder.UseSetting("Llm:DefaultModelId", DefaultModelId);
        builder.UseSetting("Llm:Models:claude-haiku:Enabled", "false");
        builder.UseSetting("Llm:Models:claude-opus:Enabled", "false");
        foreach (var (id, name, input, output) in new[]
                 { (DefaultModelId, "Modelo de test", "2", "10"), (OtherModelId, "Otro modelo de test", "4", "20") })
        {
            builder.UseSetting($"Llm:Models:{id}:DisplayName", name);
            builder.UseSetting($"Llm:Models:{id}:Provider", "Ollama");
            builder.UseSetting($"Llm:Models:{id}:ProviderModelId", $"fake-{id}");
            builder.UseSetting($"Llm:Models:{id}:InputPricePerMillion", input);
            builder.UseSetting($"Llm:Models:{id}:OutputPricePerMillion", output);
        }

        builder.ConfigureTestServices(services =>
        {
            // El último registro con la misma clave gana: sustituye a los clientes reales.
            services.AddKeyedSingleton<IChatClient>(DefaultModelId, ChatClient);
            services.AddKeyedSingleton<IChatClient>(OtherModelId, ChatClient);
        });
    }

    /// <summary>Ejecuta código con un AppDbContext de un scope nuevo.</summary>
    public async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await action(db);
    }

    public Task WithDbAsync(Func<AppDbContext, Task> action) =>
        WithDbAsync(async db => { await action(db); return true; });
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ChatStreamApiFactory>
{
    public const string Name = "api";
}
