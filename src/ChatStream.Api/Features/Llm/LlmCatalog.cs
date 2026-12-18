using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace ChatStream.Api.Features.Llm;

public sealed record LlmModel(
    string Id,
    string DisplayName,
    LlmProvider Provider,
    string ProviderModelId,
    decimal InputPricePerMillion,
    decimal OutputPricePerMillion);

/// <summary>Vista de solo lectura de los modelos habilitados y acceso a su IChatClient.</summary>
public sealed class LlmCatalog(IOptions<LlmOptions> options, IServiceProvider services)
{
    private readonly LlmOptions _options = options.Value;

    public IReadOnlyList<LlmModel> Models { get; } = options.Value.EnabledModels
        .Select(m => new LlmModel(
            m.Key,
            m.Value.DisplayName,
            m.Value.Provider!.Value,
            m.Value.ProviderModelId,
            m.Value.InputPricePerMillion,
            m.Value.OutputPricePerMillion))
        .OrderBy(m => m.DisplayName, StringComparer.CurrentCulture)
        .ToList();

    public LlmModel Default => Models.Single(m => string.Equals(m.Id, _options.DefaultModelId, StringComparison.OrdinalIgnoreCase));

    public string SystemPrompt => _options.SystemPrompt;
    public int MaxHistoryMessages => _options.MaxHistoryMessages;
    public int MaxOutputTokens => _options.MaxOutputTokens;

    public LlmModel? Find(string? id) =>
        Models.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase));

    public IChatClient GetClient(LlmModel model) => services.GetRequiredKeyedService<IChatClient>(model.Id);
}
