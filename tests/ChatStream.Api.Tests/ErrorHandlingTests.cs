using System.Net;
using System.Text;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;

namespace ChatStream.Api.Tests;

/// <summary>Un cuerpo ilegible es un error del cliente (400), también en Development.</summary>
[Collection(ApiCollection.Name)]
public class ErrorHandlingTests(ChatStreamApiFactory factory)
{
    [Theory]
    [InlineData("Testing")]
    [InlineData("Development")]
    public async Task Un_JSON_invalido_responde_400_y_no_500(string environment)
    {
        await using var app = factory.WithWebHostBuilder(b => b.UseEnvironment(environment));
        var client = app.CreateClient();
        client.WithToken((await AuthApi.RegisterAndLoginAsync(client)).AccessToken);

        // "ó" en Latin-1 (0xF3): no es UTF-8 válido.
        var body = new ByteArrayContent([.. Encoding.ASCII.GetBytes("{\"title\":\"Verificaci"), 0xF3, .. Encoding.ASCII.GetBytes("n\"}")]);
        body.Headers.ContentType = new("application/json");
        var response = await client.PostAsync("/api/conversations", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
