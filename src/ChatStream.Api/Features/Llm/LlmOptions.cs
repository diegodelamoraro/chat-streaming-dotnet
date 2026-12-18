namespace ChatStream.Api.Features.Llm;

public enum LlmProvider
{
    Claude,
    AzureOpenAI,
    OpenAI,
    Ollama,
}

/// <summary>Sección "Llm" de la configuración (design.md, decisión 6).</summary>
public sealed class LlmOptions
{
    public const string Section = "Llm";

    /// <summary>Id interno del modelo por defecto; debe ser uno de los modelos habilitados.</summary>
    public string? DefaultModelId { get; set; }

    /// <summary>Instrucciones del sistema, iguales para todos los proveedores.</summary>
    public string SystemPrompt { get; set; } = "";

    public int MaxOutputTokens { get; set; } = 2048;

    /// <summary>Máximo de mensajes anteriores que se reenvían al modelo.</summary>
    public int MaxHistoryMessages { get; set; } = 50;

    public LlmProvidersOptions Providers { get; set; } = new();

    /// <summary>Catálogo de modelos; la clave es el id interno (p. ej. "claude-haiku").</summary>
    public Dictionary<string, LlmModelOptions> Models { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<KeyValuePair<string, LlmModelOptions>> EnabledModels => Models.Where(m => m.Value.Enabled);

    public ProviderOptions For(LlmProvider provider) => provider switch
    {
        LlmProvider.Claude => Providers.Claude,
        LlmProvider.AzureOpenAI => Providers.AzureOpenAI,
        LlmProvider.OpenAI => Providers.OpenAI,
        LlmProvider.Ollama => Providers.Ollama,
        _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
    };
}

/// <summary>Credenciales y endpoints. Las claves solo se guardan en user-secrets (local) o Key Vault (Azure).</summary>
public sealed class LlmProvidersOptions
{
    public ProviderOptions Claude { get; set; } = new();
    public ProviderOptions AzureOpenAI { get; set; } = new();
    public ProviderOptions OpenAI { get; set; } = new();
    public ProviderOptions Ollama { get; set; } = new();
}

public sealed class ProviderOptions
{
    public string? ApiKey { get; set; }
    public string? Endpoint { get; set; }
}

public sealed class LlmModelOptions
{
    public bool Enabled { get; set; } = true;
    public string DisplayName { get; set; } = "";
    public LlmProvider? Provider { get; set; }

    /// <summary>Identificador del modelo en el proveedor (o nombre del deployment en Azure OpenAI).</summary>
    public string ProviderModelId { get; set; } = "";

    /// <summary>Dólares por millón de tokens de entrada.</summary>
    public decimal InputPricePerMillion { get; set; }

    /// <summary>Dólares por millón de tokens de salida.</summary>
    public decimal OutputPricePerMillion { get; set; }
}
