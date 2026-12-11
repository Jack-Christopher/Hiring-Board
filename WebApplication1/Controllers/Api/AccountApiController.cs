using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WebApplication1.Dtos;
using WebApplication1.Identity;

namespace WebApplication1.Controllers.Api;

/// <summary>
/// Canje de correo y contraseña por un JWT. No abre sesión de cookie:
/// <c>CheckPasswordSignInAsync</c> valida y cuenta el bloqueo sin escribir la cookie de la pantalla.
/// </summary>
[ApiController]
[Route("api/account")]
[AllowAnonymous]
[Produces("application/json")]
public class AccountApiController : ControllerBase
{
    private readonly UserManager<AppUser> _users;
    private readonly SignInManager<AppUser> _signIn;
    private readonly JwtTokenService _tokens;
    private readonly ILogger<AccountApiController> _logger;

    public AccountApiController(
        UserManager<AppUser> users,
        SignInManager<AppUser> signIn,
        JwtTokenService tokens,
        ILogger<AccountApiController> logger)
    {
        _users = users;
        _signIn = signIn;
        _tokens = tokens;
        _logger = logger;
    }

    [HttpPost("token")]
    [EnableRateLimiting("login")]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<TokenResponse>> Token(TokenRequest request)
    {
        var user = await _users.FindByEmailAsync(request.Email);
        if (user is null)
        {
            _logger.LogWarning("Token rechazado para {Email}", request.Email);
            return Unauthorized(new { title = "Correo o contraseña incorrectos." });
        }

        var check = await _signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (check.IsLockedOut)
            return StatusCode(StatusCodes.Status429TooManyRequests, new { title = "La cuenta está bloqueada unos minutos." });

        if (!check.Succeeded)
        {
            _logger.LogWarning("Token rechazado para {Email}", request.Email);
            return Unauthorized(new { title = "Correo o contraseña incorrectos." });
        }

        var roles = await _users.GetRolesAsync(user);
        var token = _tokens.Create(user, roles, out var expiresAt);
        return Ok(new TokenResponse { AccessToken = token, ExpiresAt = expiresAt });
    }
}
