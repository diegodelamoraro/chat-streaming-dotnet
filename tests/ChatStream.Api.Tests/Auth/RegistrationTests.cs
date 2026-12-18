using System.Net;
using System.Net.Http.Json;
using ChatStream.Api.Features.Auth;
using ChatStream.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ChatStream.Api.Tests.Auth;

/// <summary>Tarea 3.1 — Requirement: Registro de usuario.</summary>
[Collection(ApiCollection.Name)]
public class RegistrationTests(ChatStreamApiFactory factory)
{
    [Fact]
    public async Task Registro_correcto_crea_la_cuenta_sin_devolver_la_contrasena()
    {
        var client = factory.CreateClient();
        var email = AuthApi.NewEmail();

        var response = await AuthApi.RegisterAsync(client, email);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(AuthApi.ValidPassword, body);

        var user = await factory.WithDbAsync(db => db.Users.SingleAsync(u => u.Email == email));
        Assert.NotEqual(AuthApi.ValidPassword, user.PasswordHash);
    }

    [Fact]
    public async Task Email_ya_registrado_con_otras_mayusculas_se_rechaza_y_no_crea_otra_cuenta()
    {
        var client = factory.CreateClient();
        var email = AuthApi.NewEmail();
        (await AuthApi.RegisterAsync(client, email)).EnsureSuccessStatusCode();

        var response = await AuthApi.RegisterAsync(client, email.ToUpperInvariant());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Contains("DuplicateEmail", problem!.Errors.Keys);

        var count = await factory.WithDbAsync(db =>
            db.Users.CountAsync(u => u.NormalizedEmail == email.ToUpperInvariant()));
        Assert.Equal(1, count);
    }

    [Theory]
    [InlineData("abc123", "PasswordTooShort")]
    [InlineData("solo-letras", "PasswordRequiresDigit")]
    [InlineData("12345678", RequireLetterPasswordValidator.ErrorCode)]
    public async Task Contrasena_debil_se_rechaza_indicando_la_regla(string password, string expectedError)
    {
        var client = factory.CreateClient();
        var email = AuthApi.NewEmail();

        var response = await AuthApi.RegisterAsync(client, email, password);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Contains(expectedError, problem!.Errors.Keys);
        Assert.False(await factory.WithDbAsync(db => db.Users.AnyAsync(u => u.Email == email)));
    }
}
