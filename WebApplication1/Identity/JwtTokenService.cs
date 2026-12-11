using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using WebApplication1.Options;

namespace WebApplication1.Identity;

/// <summary>
/// Emite el token que la API acepta. No entra al <c>DbContext</c>:
/// el controller ya comprobó correo y contraseña con Identity y le pasa el usuario y sus roles.
/// </summary>
public class JwtTokenService
{
    private readonly JwtOptions _options;

    public JwtTokenService(IOptions<JwtOptions> options)
    {
        _options = options.Value;
    }

    public string Create(AppUser user, IEnumerable<string> roles, out DateTime expiresAt)
    {
        var minutes = _options.ExpiresMinutes > 0 ? _options.ExpiresMinutes : 60;
        expiresAt = DateTime.UtcNow.AddMinutes(minutes);

        // Los mismos tipos de claim que la cookie de Identity.
        // Si el JWT usara "role" pelado y la cookie el claim largo, [Authorize(Roles)]
        // aceptaría una puerta y rechazaría la otra.
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Name, user.Email ?? user.UserName ?? user.Id),
            new(ClaimTypes.Email, user.Email ?? string.Empty)
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Key));
        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            expires: expiresAt,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
