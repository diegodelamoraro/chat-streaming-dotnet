using System.Net;
using System.Net.Http.Json;
using ChatStream.Api.Features.Auth;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ChatStream.Api.Tests.Auth;

/// <summary>Tarea 3.2 — Requirements: Inicio de sesión y Renovación de sesión.</summary>
[Collection(ApiCollection.Name)]
public class LoginAndRefreshTests(ChatStreamApiFactory factory)
{
    [Fact]
    public async Task Login_correcto_devuelve_token_de_acceso_caducidad_y_token_de_renovacion()
    {
        var client = factory.CreateClient();

        var tokens = await AuthApi.RegisterAndLoginAsync(client);

        Assert.Equal("Bearer", tokens.TokenType);
        Assert.False(string.IsNullOrEmpty(tokens.AccessToken));
        Assert.False(string.IsNullOrEmpty(tokens.RefreshToken));
        Assert.Equal((long)AuthSetup.AccessTokenLifetime.TotalSeconds, tokens.ExpiresIn);
    }

    [Fact]
    public async Task Email_inexistente_y_contrasena_incorrecta_dan_el_mismo_401_generico()
    {
        var client = factory.CreateClient();
        var email = AuthApi.NewEmail();
        (await AuthApi.RegisterAsync(client, email)).EnsureSuccessStatusCode();

        var wrongPassword = await AuthApi.LoginAsync(client, email, "otra-clave-9");
        var unknownEmail = await AuthApi.LoginAsync(client, AuthApi.NewEmail());

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);

        var p1 = await wrongPassword.Content.ReadFromJsonAsync<ProblemDetails>();
        var p2 = await unknownEmail.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal(AuthEndpoints.InvalidCredentialsMessage, p1!.Detail);
        Assert.Equal(p1.Detail, p2!.Detail);
        Assert.Equal(p1.Title, p2.Title);
    }

    [Fact]
    public async Task Refresh_valido_devuelve_un_nuevo_token_de_acceso()
    {
        var client = factory.CreateClient();
        var tokens = await AuthApi.RegisterAndLoginAsync(client);

        var response = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = tokens.RefreshToken });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var renewed = await response.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.False(string.IsNullOrEmpty(renewed!.AccessToken));

        // El token renovado sirve para autenticarse (una ruta inexistente da 404, no 401).
        var authenticated = factory.CreateClient().WithToken(renewed.AccessToken);
        Assert.Equal(HttpStatusCode.NotFound, (await authenticated.GetAsync("/api/no-existe")).StatusCode);
    }

    [Fact]
    public async Task Refresh_manipulado_responde_401()
    {
        var client = factory.CreateClient();
        var tokens = await AuthApi.RegisterAndLoginAsync(client);
        var tampered = tokens.RefreshToken[..^4] + "AAAA";

        var response = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = tampered });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Refresh_caducado_responde_401()
    {
        var clock = new MutableTimeProvider(DateTimeOffset.UtcNow);
        await using var app = factory.WithWebHostBuilder(b =>
            b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(clock)));
        var client = app.CreateClient();
        var tokens = await AuthApi.RegisterAndLoginAsync(client);

        clock.Advance(AuthSetup.RefreshTokenLifetime + TimeSpan.FromMinutes(1));
        var response = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = tokens.RefreshToken });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("POST", "/api/auth/forgotPassword")]
    [InlineData("POST", "/api/auth/resetPassword")]
    [InlineData("GET", "/api/auth/confirmEmail")]
    [InlineData("POST", "/api/auth/resendConfirmationEmail")]
    [InlineData("POST", "/api/auth/manage/2fa")]
    [InlineData("GET", "/api/auth/manage/info")]
    [InlineData("POST", "/register")]
    [InlineData("POST", "/login")]
    public async Task Endpoints_de_Identity_no_usados_devuelven_404(string method, string path)
    {
        var client = factory.CreateClient();
        var tokens = await AuthApi.RegisterAndLoginAsync(client);
        client.WithToken(tokens.AccessToken);

        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method == "POST")
            request.Content = JsonContent.Create(new { email = "x@test.local" });

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
