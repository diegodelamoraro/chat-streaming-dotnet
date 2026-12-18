using System.Net;
using System.Net.Http.Json;
using ChatStream.Api.Features.Llm;
using ChatStream.Api.Tests.Infrastructure;

namespace ChatStream.Api.Tests.Llm;

/// <summary>Tarea 4.3 — Requirement: Listar modelos disponibles.</summary>
[Collection(ApiCollection.Name)]
public class ModelsEndpointTests(ChatStreamApiFactory factory)
{
    [Fact]
    public async Task Devuelve_solo_los_modelos_habilitados_con_precios_y_el_por_defecto()
    {
        var client = factory.CreateClient();
        var tokens = await AuthApi.RegisterAndLoginAsync(client);
        client.WithToken(tokens.AccessToken);

        var response = await client.GetFromJsonAsync<ModelsResponse>("/api/models");

        Assert.Equal(ChatStreamApiFactory.DefaultModelId, response!.DefaultModelId);
        Assert.Equal(
            [ChatStreamApiFactory.DefaultModelId, ChatStreamApiFactory.OtherModelId],
            response.Models.Select(m => m.Id).Order());
        Assert.DoesNotContain(response.Models, m => m.Id == ChatStreamApiFactory.DisabledModelId);

        var model = Assert.Single(response.Models, m => m.IsDefault);
        Assert.Equal(ChatStreamApiFactory.DefaultModelId, model.Id);
        Assert.Equal("Modelo de test", model.DisplayName);
        Assert.Equal("Ollama", model.Provider);
        Assert.Equal(2m, model.InputPricePerMillion);
        Assert.Equal(10m, model.OutputPricePerMillion);
    }

    [Fact]
    public async Task No_expone_credenciales_ni_endpoints()
    {
        var client = factory.CreateClient();
        var tokens = await AuthApi.RegisterAndLoginAsync(client);
        client.WithToken(tokens.AccessToken);

        var json = await client.GetStringAsync("/api/models");

        Assert.DoesNotContain("apiKey", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("endpoint", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("localhost", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("providerModelId", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Sin_token_responde_401()
    {
        var response = await factory.CreateClient().GetAsync("/api/models");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
