using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using ChatStream.Api.Features.Auth;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ChatStream.Api.Tests.Auth;

/// <summary>Tarea 3.3 — Requirement: Protección de endpoints.</summary>
[Collection(ApiCollection.Name)]
public partial class AuthorizationTests(ChatStreamApiFactory factory)
{
    /// <summary>Únicos endpoints que pueden responder sin token. Añadir uno aquí debe ser una decisión consciente.</summary>
    private static readonly string[] AnonymousEndpoints =
    [
        "GET /health",
        "GET /alive",
        "POST /api/auth/register",
        "POST /api/auth/login",
        "POST /api/auth/refresh",
    ];

    /// <summary>Rutas de negocio de la spec (se irán implementando en los grupos 4–7).</summary>
    public static TheoryData<string, string> BusinessRoutes => new()
    {
        { "GET", "/api/models" },
        { "GET", "/api/usage" },
        { "GET", "/api/conversations" },
        { "POST", "/api/conversations" },
        { "GET", $"/api/conversations/{Guid.NewGuid()}" },
        { "PATCH", $"/api/conversations/{Guid.NewGuid()}" },
        { "DELETE", $"/api/conversations/{Guid.NewGuid()}" },
        { "POST", $"/api/conversations/{Guid.NewGuid()}/messages" },
    };

    [Fact]
    public async Task Todo_endpoint_mapeado_que_no_es_anonimo_responde_401_sin_token()
    {
        var client = factory.CreateClient();
        var endpoints = MappedEndpoints();

        var anonymous = endpoints.Where(e => e.IsAnonymous).Select(e => e.Key).Order().ToArray();
        Assert.Equal(AnonymousEndpoints.Order(), anonymous);

        foreach (var endpoint in endpoints.Where(e => !e.IsAnonymous))
        {
            var response = await client.SendAsync(endpoint.CreateRequest());
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized,
                $"{endpoint.Key} respondió {(int)response.StatusCode} sin token");
        }
    }

    [Theory]
    [MemberData(nameof(BusinessRoutes))]
    public async Task Rutas_de_negocio_sin_token_responden_401(string method, string path)
    {
        var client = factory.CreateClient();

        var response = await client.SendAsync(Request(method, path));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(BusinessRoutes))]
    public async Task Rutas_de_negocio_con_token_manipulado_responden_401(string method, string path)
    {
        var client = factory.CreateClient().WithToken("token-inventado");

        var response = await client.SendAsync(Request(method, path));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Token_de_acceso_caducado_responde_401()
    {
        var clock = new MutableTimeProvider(DateTimeOffset.UtcNow);
        await using var app = factory.WithWebHostBuilder(b =>
            b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        var client = app.CreateClient();
        var tokens = await AuthApi.RegisterAndLoginAsync(client);
        client.WithToken(tokens.AccessToken);

        var valid = await client.GetAsync("/api/conversations");
        clock.Advance(AuthSetup.AccessTokenLifetime + TimeSpan.FromMinutes(1));
        var expired = await client.GetAsync("/api/conversations");

        Assert.NotEqual(HttpStatusCode.Unauthorized, valid.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
    }

    private List<MappedEndpoint> MappedEndpoints()
    {
        factory.CreateClient();
        var sources = factory.Services.GetRequiredService<EndpointDataSource>();
        return sources.Endpoints
            .OfType<RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                .Select(m => new MappedEndpoint(
                    m,
                    "/" + e.RoutePattern.RawText!.TrimStart('/'),
                    e.Metadata.GetMetadata<IAllowAnonymous>() is not null)))
            .DistinctBy(e => e.Key)
            .ToList();
    }

    private static HttpRequestMessage Request(string method, string path)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method is "POST" or "PATCH" or "PUT")
            request.Content = JsonContent.Create(new { });
        return request;
    }

    private sealed partial record MappedEndpoint(string Method, string Pattern, bool IsAnonymous)
    {
        public string Key => $"{Method} {Pattern}";

        /// <summary>Sustituye los parámetros de ruta ({id:guid}…) por un Guid.</summary>
        public HttpRequestMessage CreateRequest() =>
            Request(Method, RouteParameter().Replace(Pattern, Guid.NewGuid().ToString()));

        [GeneratedRegex(@"\{[^}]+\}")]
        private static partial Regex RouteParameter();
    }
}
