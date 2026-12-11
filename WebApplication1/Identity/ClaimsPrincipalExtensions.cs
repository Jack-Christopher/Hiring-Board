using System.Security.Claims;

namespace WebApplication1.Identity;

/// <summary>
/// La cookie y el JWT escriben el mismo claim de id. Esta lectura no cambia según la puerta.
/// </summary>
public static class ClaimsPrincipalExtensions
{
    public static string GetUserId(this ClaimsPrincipal principal)
    {
        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
            throw new InvalidOperationException("La petición autenticada no trae el id del usuario.");

        return userId;
    }
}
