using ChatStream.Api.Data;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace ChatStream.Api.Features.Auth;

public sealed record RegisterRequest(string? Email, string? Password);
public sealed record LoginRequest(string? Email, string? Password);
public sealed record RefreshRequest(string? RefreshToken);

/// <summary>
/// Solo registro, login y refresh (spec user-auth). No se usa MapIdentityApi porque expone además
/// confirmación de email, 2FA, recuperación de contraseña y /manage, que no forman parte de la spec.
/// La lógica replica la de MapIdentityApi con las mismas piezas de Identity.
/// </summary>
public static class AuthEndpoints
{
    public const string InvalidCredentialsMessage = "Email o contraseña incorrectos.";

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/auth").AllowAnonymous().WithTags("Auth");

        group.MapPost("/register", RegisterAsync);
        group.MapPost("/login", LoginAsync);
        group.MapPost("/refresh", RefreshAsync);

        return routes;
    }

    private static async Task<Results<Ok, ValidationProblem>> RegisterAsync(
        RegisterRequest request, UserManager<AppUser> userManager)
    {
        var email = request.Email?.Trim() ?? "";
        var user = new AppUser { UserName = email, Email = email };

        var result = await userManager.CreateAsync(user, request.Password ?? "");
        if (!result.Succeeded)
        {
            var errors = result.Errors
                .GroupBy(e => e.Code)
                .ToDictionary(g => g.Key, g => g.Select(e => e.Description).Distinct().ToArray());
            return TypedResults.ValidationProblem(errors);
        }

        return TypedResults.Ok();
    }

    private static async Task<Results<EmptyHttpResult, ProblemHttpResult>> LoginAsync(
        LoginRequest request, SignInManager<AppUser> signInManager)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
            return InvalidCredentials();

        signInManager.AuthenticationScheme = IdentityConstants.BearerScheme;
        var result = await signInManager.PasswordSignInAsync(
            request.Email.Trim(), request.Password, isPersistent: false, lockoutOnFailure: true);

        // Mismo 401 para email inexistente, contraseña incorrecta o cuenta bloqueada:
        // no se revela si el email existe.
        if (!result.Succeeded)
            return InvalidCredentials();

        // El manejador de tokens bearer escribe la respuesta (accessToken, expiresIn, refreshToken).
        return TypedResults.Empty;
    }

    private static async Task<Results<SignInHttpResult, ChallengeHttpResult>> RefreshAsync(
        RefreshRequest request,
        SignInManager<AppUser> signInManager,
        IOptionsMonitor<BearerTokenOptions> bearerOptions,
        TimeProvider time)
    {
        if (string.IsNullOrEmpty(request.RefreshToken))
            return TypedResults.Challenge();

        var protector = bearerOptions.Get(IdentityConstants.BearerScheme).RefreshTokenProtector;
        var ticket = protector.Unprotect(request.RefreshToken);

        // Token manipulado, caducado o de un usuario cuya sesión ya no es válida → 401.
        if (ticket?.Properties.ExpiresUtc is not { } expiresUtc
            || time.GetUtcNow() >= expiresUtc
            || await signInManager.ValidateSecurityStampAsync(ticket.Principal) is not { } user)
        {
            return TypedResults.Challenge();
        }

        var principal = await signInManager.CreateUserPrincipalAsync(user);
        return TypedResults.SignIn(principal, authenticationScheme: IdentityConstants.BearerScheme);
    }

    private static ProblemHttpResult InvalidCredentials() =>
        TypedResults.Problem(detail: InvalidCredentialsMessage, statusCode: StatusCodes.Status401Unauthorized);
}
