using ChatStream.Api.Features.Llm;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.Extensions.Options;

namespace ChatStream.Api.Tests.Llm;

/// <summary>Tarea 4.1 — Requirements: Modelo por defecto y Validación de credenciales al arrancar.</summary>
public class LlmOptionsValidatorTests
{
    private const string Secret = "sk-ant-NO-DEBE-APARECER-123";

    private static LlmOptions ValidOptions() => new()
    {
        DefaultModelId = "claude-haiku",
        SystemPrompt = "Eres un asistente.",
        Providers = new() { Claude = new() { ApiKey = Secret } },
        Models =
        {
            ["claude-haiku"] = new()
            {
                DisplayName = "Claude Haiku 5.5", Provider = LlmProvider.Claude,
                ProviderModelId = "claude-haiku-5-5", InputPricePerMillion = 0.10m, OutputPricePerMillion = 0.50m,
            },
        },
    };

    private static ValidateOptionsResult Validate(LlmOptions options) => new LlmOptionsValidator().Validate(null, options);

    [Fact]
    public void Configuracion_valida_pasa()
    {
        Assert.True(Validate(ValidOptions()).Succeeded);
    }

    [Fact]
    public void Sin_modelo_por_defecto_falla()
    {
        var options = ValidOptions();
        options.DefaultModelId = null;

        var result = Validate(options);

        Assert.True(result.Failed);
        Assert.Contains("Llm:DefaultModelId no está configurado", result.FailureMessage);
    }

    [Fact]
    public void Modelo_por_defecto_deshabilitado_o_inexistente_falla()
    {
        var disabled = ValidOptions();
        disabled.Models["claude-haiku"].Enabled = false;
        var unknown = ValidOptions();
        unknown.DefaultModelId = "no-existe";

        Assert.Contains("no es un modelo habilitado", Validate(disabled).FailureMessage);
        Assert.Contains("'no-existe' no es un modelo habilitado", Validate(unknown).FailureMessage);
    }

    [Fact]
    public void Falta_la_clave_del_proveedor_indica_cual_sin_mostrar_secretos()
    {
        var options = ValidOptions();
        options.Providers.Claude.ApiKey = "";
        options.Providers.OpenAI.ApiKey = Secret; // configurada, pero sin modelos que la usen

        var result = Validate(options);

        Assert.True(result.Failed);
        Assert.Contains("Proveedor Claude mal configurado: falta Llm:Providers:Claude:ApiKey", result.FailureMessage);
        Assert.DoesNotContain(Secret, result.FailureMessage);
    }

    [Theory]
    [InlineData(LlmProvider.AzureOpenAI, "Endpoint")]
    [InlineData(LlmProvider.AzureOpenAI, "ApiKey")]
    [InlineData(LlmProvider.OpenAI, "ApiKey")]
    [InlineData(LlmProvider.Ollama, "Endpoint")]
    public void Cada_proveedor_exige_sus_credenciales_o_endpoint(LlmProvider provider, string missing)
    {
        var options = ValidOptions();
        options.Models["otro"] = new()
        {
            DisplayName = "Otro", Provider = provider, ProviderModelId = "modelo",
        };
        var settings = options.For(provider);
        settings.ApiKey = missing == "ApiKey" ? null : Secret;
        settings.Endpoint = missing == "Endpoint" ? null : "https://ejemplo.test";

        var result = Validate(options);

        Assert.Contains($"falta Llm:Providers:{provider}:{missing}", result.FailureMessage);
        Assert.DoesNotContain(Secret, result.FailureMessage);
    }

    [Fact]
    public void Un_proveedor_sin_modelos_habilitados_no_necesita_credenciales()
    {
        var options = ValidOptions();
        options.Models["gpt"] = new()
        {
            Enabled = false, DisplayName = "GPT", Provider = LlmProvider.OpenAI, ProviderModelId = "gpt",
        };

        Assert.True(Validate(options).Succeeded);
    }
}

/// <summary>Tarea 4.1 — la API no arranca con la configuración inválida.</summary>
[Collection(ApiCollection.Name)]
public class LlmStartupValidationTests(ChatStreamApiFactory factory)
{
    [Fact]
    public void La_api_no_arranca_si_falta_la_clave_de_Claude_y_no_muestra_secretos()
    {
        using var app = factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Llm:DefaultModelId", "claude-haiku");
            b.UseSetting("Llm:Models:claude-haiku:Enabled", "true");
            b.UseSetting("Llm:Providers:Claude:ApiKey", "");
            b.UseSetting("Llm:Providers:OpenAI:ApiKey", "sk-secreto-que-no-debe-salir");
        });

        var ex = Assert.Throws<OptionsValidationException>(() => app.CreateClient());

        Assert.Contains("Proveedor Claude mal configurado", ex.Message);
        Assert.DoesNotContain("sk-secreto-que-no-debe-salir", ex.Message);
    }
}
