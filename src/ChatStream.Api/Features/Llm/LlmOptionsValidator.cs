using Microsoft.Extensions.Options;

namespace ChatStream.Api.Features.Llm;

/// <summary>
/// Validación al arrancar (ValidateOnStart). Los mensajes nombran la clave de configuración que falta,
/// nunca su valor, para no filtrar secretos en los logs.
/// </summary>
public sealed class LlmOptionsValidator : IValidateOptions<LlmOptions>
{
    public ValidateOptionsResult Validate(string? name, LlmOptions options)
    {
        var errors = new List<string>();
        var enabled = options.EnabledModels.ToList();

        if (enabled.Count == 0)
            errors.Add("Llm:Models no tiene ningún modelo habilitado.");

        if (string.IsNullOrWhiteSpace(options.DefaultModelId))
            errors.Add("Llm:DefaultModelId no está configurado.");
        else if (!enabled.Any(m => string.Equals(m.Key, options.DefaultModelId, StringComparison.OrdinalIgnoreCase)))
            errors.Add($"Llm:DefaultModelId '{options.DefaultModelId}' no es un modelo habilitado de Llm:Models.");

        if (string.IsNullOrWhiteSpace(options.SystemPrompt))
            errors.Add("Llm:SystemPrompt no puede estar vacío.");
        if (options.MaxOutputTokens <= 0)
            errors.Add("Llm:MaxOutputTokens debe ser mayor que 0.");
        if (options.MaxHistoryMessages <= 0)
            errors.Add("Llm:MaxHistoryMessages debe ser mayor que 0.");

        foreach (var (id, model) in enabled)
        {
            var key = $"Llm:Models:{id}";
            if (model.Provider is null)
                errors.Add($"{key}:Provider no está configurado (Claude, AzureOpenAI, OpenAI u Ollama).");
            if (string.IsNullOrWhiteSpace(model.DisplayName))
                errors.Add($"{key}:DisplayName no está configurado.");
            if (string.IsNullOrWhiteSpace(model.ProviderModelId))
                errors.Add($"{key}:ProviderModelId no está configurado.");
            if (model.InputPricePerMillion < 0 || model.OutputPricePerMillion < 0)
                errors.Add($"{key}: los precios no pueden ser negativos.");
        }

        // Credenciales: solo de los proveedores que tienen algún modelo habilitado.
        foreach (var group in enabled.Where(m => m.Value.Provider is not null).GroupBy(m => m.Value.Provider!.Value))
        {
            var provider = group.Key;
            var settings = options.For(provider);
            var models = string.Join(", ", group.Select(m => m.Key));

            foreach (var missing in MissingSettings(provider, settings))
                errors.Add($"Proveedor {provider} mal configurado: falta Llm:Providers:{provider}:{missing} (lo usan los modelos: {models}).");

            if (!string.IsNullOrWhiteSpace(settings.Endpoint) && !Uri.TryCreate(settings.Endpoint, UriKind.Absolute, out _))
                errors.Add($"Proveedor {provider} mal configurado: Llm:Providers:{provider}:Endpoint no es una URL válida.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    private static IEnumerable<string> MissingSettings(LlmProvider provider, ProviderOptions settings)
    {
        var needsKey = provider is LlmProvider.Claude or LlmProvider.OpenAI or LlmProvider.AzureOpenAI;
        var needsEndpoint = provider is LlmProvider.AzureOpenAI or LlmProvider.Ollama;

        if (needsEndpoint && string.IsNullOrWhiteSpace(settings.Endpoint))
            yield return nameof(ProviderOptions.Endpoint);
        if (needsKey && string.IsNullOrWhiteSpace(settings.ApiKey))
            yield return nameof(ProviderOptions.ApiKey);
    }
}
