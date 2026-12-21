using ChatStream.Api.Tests.Infrastructure;

namespace ChatStream.Api.Tests.Frontend;

/// <summary>Tarea 10.4 — HSTS fuera de desarrollo, solo sobre HTTPS.</summary>
[Collection(ApiCollection.Name)]
public sealed class SecurityHeadersTests(ChatStreamApiFactory factory)
{
    // UseHsts excluye localhost: se usa un host público de ejemplo.
    private HttpClient ClientFor(string scheme)
    {
        var client = factory.CreateClient();
        client.BaseAddress = new Uri($"{scheme}://chatstream.example.com");
        return client;
    }

    [Fact]
    public async Task Las_respuestas_https_incluyen_HSTS()
    {
        var response = await ClientFor("https").GetAsync("/health");

        var hsts = Assert.Single(response.Headers.GetValues("Strict-Transport-Security"));
        Assert.Contains("max-age=", hsts);
    }

    [Fact]
    public async Task Las_respuestas_http_no_incluyen_HSTS()
    {
        var response = await ClientFor("http").GetAsync("/health");

        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
    }
}
