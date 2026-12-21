using System.Net;
using ChatStream.Api.Features.Frontend;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;

namespace ChatStream.Api.Tests.Frontend;

/// <summary>Tarea 9.8 — la API sirve el build de React con fallback a index.html.</summary>
[Collection(ApiCollection.Name)]
public sealed class FrontendHostingTests(ChatStreamApiFactory factory) : IDisposable
{
    private const string IndexHtml = "<!doctype html><html><body><div id=\"root\"></div></body></html>";
    private readonly string _webRoot = Directory.CreateTempSubdirectory("chatstream-wwwroot-").FullName;

    private HttpClient CreateClient()
    {
        File.WriteAllText(Path.Combine(_webRoot, "index.html"), IndexHtml);
        Directory.CreateDirectory(Path.Combine(_webRoot, "assets"));
        File.WriteAllText(Path.Combine(_webRoot, "assets", "index-abc123.js"), "console.log('ok')");
        return factory.WithWebHostBuilder(b => b.UseSetting(WebHostDefaults.WebRootKey, _webRoot)).CreateClient();
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/conversaciones/algo")]
    public async Task Las_rutas_del_cliente_devuelven_index_html_sin_token(string path)
    {
        var response = await CreateClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(IndexHtml, await response.Content.ReadAsStringAsync());
        Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
        Assert.Equal(FrontendHosting.ContentSecurityPolicy, response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task Los_assets_con_hash_se_sirven_con_cache_inmutable()
    {
        var response = await CreateClient().GetAsync("/assets/index-abc123.js");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("immutable", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Una_ruta_api_desconocida_no_devuelve_html()
    {
        var client = CreateClient();
        client.WithToken((await AuthApi.RegisterAndLoginAsync(client)).AccessToken);

        var response = await client.GetAsync("/api/no-existe");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.NotEqual("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.False(response.Headers.Contains("Content-Security-Policy"));
    }

    [Fact]
    public async Task Las_rutas_de_la_api_siguen_exigiendo_token()
    {
        var response = await CreateClient().GetAsync("/api/conversations");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Sin_build_de_frontend_no_hay_pagina_que_servir()
    {
        // wwwroot vacío: lo que haya en el wwwroot del proyecto (tras compilar en Release) no influye.
        var emptyRoot = Directory.CreateTempSubdirectory("chatstream-empty-").FullName;
        try
        {
            var client = factory.WithWebHostBuilder(b => b.UseSetting(WebHostDefaults.WebRootKey, emptyRoot)).CreateClient();

            var response = await client.GetAsync("/");

            // Sin página que servir es una ruta desconocida más: la política por defecto exige token.
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        finally
        {
            Directory.Delete(emptyRoot, recursive: true);
        }
    }

    [Theory]
    [InlineData("/login")]
    [InlineData("/conversaciones/algo")]
    public async Task Un_POST_a_una_ruta_del_cliente_no_devuelve_la_pagina(string path)
    {
        var response = await CreateClient().PostAsync(path, null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.NotEqual("text/html", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Un_POST_sin_cuerpo_a_la_API_llega_a_su_endpoint_aunque_haya_build()
    {
        var client = CreateClient();
        client.WithToken((await AuthApi.RegisterAndLoginAsync(client)).AccessToken);

        var response = await client.PostAsync("/api/conversations", null);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    public void Dispose() => Directory.Delete(_webRoot, recursive: true);
}
