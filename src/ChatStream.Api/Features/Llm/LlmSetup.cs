using System.ClientModel;
using Anthropic;
using Azure.AI.OpenAI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OllamaSharp;

namespace ChatStream.Api.Features.Llm;

public static class LlmSetup
{
    /// <summary>
    /// Registra las opciones Llm (validadas al arrancar), el catálogo y un IChatClient con clave
    /// por cada modelo habilitado. El resto del código solo depende de IChatClient.
    /// </summary>
    public static IHostApplicationBuilder AddLlm(this IHostApplicationBuilder builder)
    {
        builder.Services.AddOptions<LlmOptions>()
            .Bind(builder.Configuration.GetSection(LlmOptions.Section))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<LlmOptions>, LlmOptionsValidator>();
        builder.Services.AddSingleton<LlmCatalog>();

        var configured = builder.Configuration.GetSection(LlmOptions.Section).Get<LlmOptions>() ?? new LlmOptions();
        foreach (var (modelId, _) in configured.EnabledModels)
        {
            builder.Services.AddKeyedSingleton<IChatClient>(modelId, (sp, _) =>
            {
                var options = sp.GetRequiredService<IOptions<LlmOptions>>().Value;
                var inner = CreateProviderClient(options, options.Models[modelId]);
                return new ChatClientBuilder(inner)
                    .UseLogging()
                    .UseOpenTelemetry()
                    .Build(sp);
            });
        }

        return builder;
    }

    /// <summary>Única pieza que conoce los SDK concretos de cada proveedor.</summary>
    internal static IChatClient CreateProviderClient(LlmOptions options, LlmModelOptions model)
    {
        var provider = model.Provider ?? throw new InvalidOperationException("Modelo sin proveedor.");
        var settings = options.For(provider);

        return provider switch
        {
            LlmProvider.Claude => new AnthropicClient { ApiKey = settings.ApiKey }
                .AsIChatClient(model.ProviderModelId, options.MaxOutputTokens),

            LlmProvider.AzureOpenAI => new AzureOpenAIClient(new Uri(settings.Endpoint!), new ApiKeyCredential(settings.ApiKey!))
                .GetChatClient(model.ProviderModelId)
                .AsIChatClient(),

            LlmProvider.OpenAI => new OpenAI.Chat.ChatClient(model.ProviderModelId, settings.ApiKey!)
                .AsIChatClient(),

            LlmProvider.Ollama => new OllamaApiClient(new Uri(settings.Endpoint!), model.ProviderModelId),

            _ => throw new ArgumentOutOfRangeException(nameof(model), provider, "Proveedor no soportado"),
        };
    }
}
