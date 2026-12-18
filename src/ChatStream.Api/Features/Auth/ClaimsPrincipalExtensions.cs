using System.Security.Claims;

namespace ChatStream.Api.Features.Auth;

public static class ClaimsPrincipalExtensions
{
    /// <summary>Id del usuario del token. Todas las consultas de datos filtran por él (aislamiento).</summary>
    public static string GetUserId(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("El token no contiene el id del usuario.");
}
