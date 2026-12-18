using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace ChatStream.Api.Tests.Infrastructure;

public sealed record TokenResponse(string TokenType, string AccessToken, long ExpiresIn, string RefreshToken);

/// <summary>Atajos para registrar usuarios e iniciar sesión desde los tests.</summary>
public static class AuthApi
{
    public const string ValidPassword = "clave-segura-1";

    public static string NewEmail() => $"user-{Guid.NewGuid():N}@test.local";

    public static Task<HttpResponseMessage> RegisterAsync(HttpClient client, string email, string password = ValidPassword) =>
        client.PostAsJsonAsync("/api/auth/register", new { email, password });

    public static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password = ValidPassword) =>
        client.PostAsJsonAsync("/api/auth/login", new { email, password });

    /// <summary>Registra un usuario nuevo, inicia sesión y devuelve sus tokens.</summary>
    public static async Task<TokenResponse> RegisterAndLoginAsync(HttpClient client, string? email = null)
    {
        email ??= NewEmail();
        (await RegisterAsync(client, email)).EnsureSuccessStatusCode();
        var login = await LoginAsync(client, email);
        login.EnsureSuccessStatusCode();
        return (await login.Content.ReadFromJsonAsync<TokenResponse>())!;
    }

    public static HttpClient WithToken(this HttpClient client, string accessToken)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }
}

/// <summary>Reloj controlable para probar caducidades sin esperar.</summary>
public sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan delta) => _now += delta;
}
