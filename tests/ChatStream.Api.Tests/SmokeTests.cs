using System.Net;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ChatStream.Api.Tests;

[Collection(ApiCollection.Name)]
public class SmokeTests(ChatStreamApiFactory factory)
{
    [Fact]
    public async Task La_api_arranca_contra_postgres_y_health_responde_200()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Las_migraciones_se_aplican_al_arrancar()
    {
        factory.CreateClient(); // fuerza el arranque de la API

        var pendientes = await factory.WithDbAsync(db => db.Database.GetPendingMigrationsAsync());

        Assert.Empty(pendientes);
    }
}
