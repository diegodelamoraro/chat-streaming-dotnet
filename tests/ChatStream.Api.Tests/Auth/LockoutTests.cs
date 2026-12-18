using System.Net;
using System.Net.Http.Json;
using ChatStream.Api.Features.Auth;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ChatStream.Api.Tests.Auth;

/// <summary>Tarea 3.4 — Requirement: Limitación de intentos de inicio de sesión.</summary>
[Collection(ApiCollection.Name)]
public class LockoutTests(ChatStreamApiFactory factory)
{
    [Fact]
    public async Task Tras_5_fallos_el_sexto_intento_con_la_contrasena_correcta_se_rechaza_durante_5_minutos()
    {
        var client = factory.CreateClient();
        var email = AuthApi.NewEmail();
        (await AuthApi.RegisterAsync(client, email)).EnsureSuccessStatusCode();

        for (var i = 0; i < 5; i++)
        {
            var failed = await AuthApi.LoginAsync(client, email, "clave-mala-1");
            Assert.Equal(HttpStatusCode.Unauthorized, failed.StatusCode);
        }

        var before = DateTimeOffset.UtcNow;
        var sixth = await AuthApi.LoginAsync(client, email);

        Assert.Equal(HttpStatusCode.Unauthorized, sixth.StatusCode);
        var problem = await sixth.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal(AuthEndpoints.InvalidCredentialsMessage, problem!.Detail); // no revela el bloqueo

        var lockoutEnd = await factory.WithDbAsync(db =>
            db.Users.Where(u => u.Email == email).Select(u => u.LockoutEnd).SingleAsync());
        Assert.NotNull(lockoutEnd);
        Assert.InRange(lockoutEnd.Value - before, TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task Cuatro_fallos_no_bloquean_la_cuenta()
    {
        var client = factory.CreateClient();
        var email = AuthApi.NewEmail();
        (await AuthApi.RegisterAsync(client, email)).EnsureSuccessStatusCode();

        for (var i = 0; i < 4; i++)
            await AuthApi.LoginAsync(client, email, "clave-mala-1");

        var response = await AuthApi.LoginAsync(client, email);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
