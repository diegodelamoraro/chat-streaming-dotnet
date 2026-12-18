namespace ChatStream.Api.Features.Llm;

public sealed record ModelDto(
    string Id,
    string DisplayName,
    string Provider,
    decimal InputPricePerMillion,
    decimal OutputPricePerMillion,
    bool IsDefault);

public sealed record ModelsResponse(string DefaultModelId, IReadOnlyList<ModelDto> Models);

public static class ModelsEndpoints
{
    /// <summary>GET /api/models — solo modelos habilitados; nunca credenciales ni endpoints.</summary>
    public static IEndpointRouteBuilder MapModelsEndpoints(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/models", (LlmCatalog catalog) =>
        {
            var defaultId = catalog.Default.Id;
            var models = catalog.Models
                .Select(m => new ModelDto(
                    m.Id,
                    m.DisplayName,
                    m.Provider.ToString(),
                    m.InputPricePerMillion,
                    m.OutputPricePerMillion,
                    m.Id == defaultId))
                .ToList();
            return TypedResults.Ok(new ModelsResponse(defaultId, models));
        })
        .WithTags("Models");

        return routes;
    }
}
