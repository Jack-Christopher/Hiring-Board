using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WebApplication1.Data;
using WebApplication1.Hiring;
using WebApplication1.Identity;
using WebApplication1.ViewModels;

namespace WebApplication1.Controllers;

/// <summary>
/// Puerta de la cookie. El HTML de login está escrito aquí, no en la librería de UI de Identity,
/// para que el recorrido se lea en este proyecto. La clase exige usuario, y cada acción pública
/// se marca <c>[AllowAnonymous]</c>: al revés, el anónimo del controller anularía el <c>[Authorize]</c> de Salir.
/// </summary>
[Authorize]
public class AccountController : Controller
{
    private readonly SignInManager<AppUser> _signIn;
    private readonly UserManager<AppUser> _users;
    private readonly AppDbContext _db;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        SignInManager<AppUser> signIn,
        UserManager<AppUser> users,
        AppDbContext db,
        ILogger<AccountController> logger)
    {
        _signIn = signIn;
        _users = users;
        _db = db;
        _logger = logger;
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Jobs");

        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    /// <summary>
    /// El límite por IP frena un bucle de contraseñas. Identity, además, bloquea la cuenta
    /// a la quinta falla. El mensaje de error no dice si el correo existe.
    /// </summary>
    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var result = await _signIn.PasswordSignInAsync(
            model.Email,
            model.Password,
            isPersistent: false,
            lockoutOnFailure: true);

        if (result.Succeeded)
            return LocalRedirectOrNotes(model.ReturnUrl);

        if (result.IsLockedOut)
        {
            _logger.LogWarning("Cuenta {Email} bloqueada por intentos fallidos", model.Email);
            ModelState.AddModelError(string.Empty, "La cuenta está bloqueada unos minutos. Inténtalo más tarde.");
            return View(model);
        }

        _logger.LogWarning("Inicio de sesión fallido para {Email}", model.Email);
        ModelState.AddModelError(string.Empty, "Correo o contraseña incorrectos.");
        return View(model);
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Register()
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Jobs");

        return View(new RegisterViewModel());
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var user = new AppUser
        {
            UserName = model.Email,
            Email = model.Email,
            EmailConfirmed = true
        };

        var created = await _users.CreateAsync(user, model.Password);
        if (!created.Succeeded)
        {
            foreach (var error in created.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            return View(model);
        }

        // El rol sale de la constante, no del formulario. Nadie se registra como admin ni como reclutador.
        var assigned = await _users.AddToRoleAsync(user, AppRoles.Candidate);
        if (!assigned.Succeeded)
        {
            foreach (var error in assigned.Errors)
                ModelState.AddModelError(string.Empty, error.Description);
            return View(model);
        }

        _db.CandidateProfiles.Add(new CandidateProfile
        {
            UserId = user.Id,
            DisplayName = user.Email ?? "Candidato"
        });
        await _db.SaveChangesAsync();

        await _signIn.SignInAsync(user, isPersistent: false);
        return RedirectToAction("Index", "Jobs");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signIn.SignOutAsync();
        return RedirectToAction("Index", "Home");
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Denied()
    {
        return View();
    }

    /// <summary>
    /// <c>returnUrl</c> llega en la query cuando la autorización redirige al login.
    /// Si no es una ruta local, se ignora: si no, un enlace podría mandar al usuario a otro sitio
    /// justo después de escribir la contraseña.
    /// </summary>
    private IActionResult LocalRedirectOrNotes(string? returnUrl)
    {
        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            return Redirect(returnUrl);

        return RedirectToAction("Index", "Jobs");
    }
}
