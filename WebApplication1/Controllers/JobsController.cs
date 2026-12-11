using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Options;
using WebApplication1.Hiring;
using WebApplication1.Identity;
using WebApplication1.Options;

namespace WebApplication1.Controllers;

/// <summary>
/// Tablero público. Pide <see cref="IJobBoard"/>, que en DI es el decorador de Redis.
/// Esta clase no sabe si la lista salió de la caché. La versión de la API está en el controller de JSON;
/// esta pantalla es el HTML. Output cache solo en el GET anónimo: la vista no imprime el nombre.
/// </summary>
public class JobsController : Controller
{
    private readonly IJobBoard _board;
    private readonly HiringQueries _queries;
    private readonly ApplicationWorkflow _applications;
    private readonly HiringOptions _options;

    public JobsController(IJobBoard board, HiringQueries queries, ApplicationWorkflow applications, IOptions<HiringOptions> options)
    {
        _board = board;
        _queries = queries;
        _applications = applications;
        _options = options.Value;
    }

    [AllowAnonymous]
    [OutputCache(PolicyName = "public-board")]
    public async Task<IActionResult> Index(string? q, int page = 1, CancellationToken cancellationToken = default)
    {
        var size = Math.Clamp(_options.PageSize, 1, _options.MaxPageSize);
        var result = await _board.SearchAsync(q, page, size, cancellationToken);
        ViewData["Query"] = q;
        return View(result);
    }

    [AllowAnonymous]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken = default)
    {
        var job = await _queries.FindOpenAsync(id, cancellationToken);
        if (job is null)
            return NotFound();
        return View(job);
    }

    [Authorize(Roles = AppRoles.Candidate)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Apply(int id, CancellationToken cancellationToken)
    {
        await _applications.ApplyAsync(id, User.GetUserId(), cancellationToken);
        TempData["Flash"] = "Postulación enviada.";
        return RedirectToAction(nameof(Details), new { id });
    }
}
