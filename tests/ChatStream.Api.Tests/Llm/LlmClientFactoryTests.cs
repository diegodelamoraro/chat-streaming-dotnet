using ChatStream.Api.Features.Llm;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ChatStream.Api.Tests.Llm;

/// <summary>Tarea 4.2 — cada modelo habilitado resuelve su IChatClient (sin llamar a ningún proveedor).</summary>
public class LlmClientFactoryTests
{
    private static readonly Dictionary<string, string?> Config = new()
    {
        ["Llm:DefaultModelId"] = "claude",
        ["Llm:SystemPrompt"] = "Eres un asistente.",
        ["Llm:Providers:Claude:ApiKey"] = "clave-falsa",
        ["Llm:Providers:AzureOpenAI:Endpoint"] = "https://ejemplo.openai.azure.com",
        ["Llm:Providers:AzureOpenAI:ApiKey"] = "clave-falsa",
        ["Llm:Providers:OpenAI:ApiKey"] = "clave-falsa",
        ["Llm:Providers:Ollama:Endpoint"] = "http://localhost:11434",
        ["Llm:Models:claude:DisplayName"] = "Claude",
        ["Llm:Models:claude:Provider"] = "Claude",
        ["Llm:Models:claude:ProviderModelId"] = "claude-haiku-5-5",
        ["Llm:Models:azure:DisplayName"] = "Azure",
        ["Llm:Models:azure:Provider"] = "AzureOpenAI",
        ["Llm:Models:azure:ProviderModelId"] = "mi-deployment",
        ["Llm:Models:openai:DisplayName"] = "OpenAI",
        ["Llm:Models:openai:Provider"] = "OpenAI",
        ["Llm:Models:openai:ProviderModelId"] = "gpt-modelo",
        ["Llm:Models:ollama:DisplayName"] = "Ollama",
        ["Llm:Models:ollama:Provider"] = "Ollama",
        ["Llm:Models:ollama:ProviderModelId"] = "llama3.2",
        ["Llm:Models:apagado:Enabled"] = "false",
        ["Llm:Models:apagado:DisplayName"] = "Apagado",
        ["Llm:Models:apagado:Provider"] = "Ollama",
        ["Llm:Models:apagado:ProviderModelId"] = "x",
    };

    private static IServiceProvider BuildServices()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(Config);
        builder.Services.AddLogging();
        builder.AddLlm();
        return builder.Build().Services;
    }

    [Theory]
    [InlineData("claude", "claude-haiku-5-5")]
    [InlineData("azure", "mi-deployment")]
    [InlineData("openai", "gpt-modelo")]
    [InlineData("ollama", "llama3.2")]
    public void Cada_modelo_habilitado_resuelve_su_cliente_con_telemetria_y_logging(string modelId, string providerModelId)
    {
        var services = BuildServices();

        var client = services.GetRequiredKeyedService<IChatClient>(modelId);

        Assert.NotNull(client.GetService<OpenTelemetryChatClient>());
        Assert.NotNull(client.GetService<LoggingChatClient>());
        var metadata = client.GetService<ChatClientMetadata>();
        Assert.Equal(providerModelId, metadata?.DefaultModelId);
    }

    [Fact]
    public void Un_modelo_deshabilitado_no_tiene_cliente()
    {
        var services = BuildServices();

        Assert.Null(services.GetKeyedService<IChatClient>("apagado"));
    }

    [Fact]
    public void El_catalogo_solo_expone_los_habilitados_y_el_por_defecto()
    {
        var catalog = BuildServices().GetRequiredService<LlmCatalog>();

        Assert.Equal(["azure", "claude", "ollama", "openai"], catalog.Models.Select(m => m.Id).Order());
        Assert.Equal("claude", catalog.Default.Id);
        Assert.Null(catalog.Find("apagado"));
    }
}
