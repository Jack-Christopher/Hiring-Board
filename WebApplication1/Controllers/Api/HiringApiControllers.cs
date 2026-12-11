using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WebApplication1.Data;
using WebApplication1.Hiring;
using WebApplication1.Identity;
using WebApplication1.Options;

namespace WebApplication1.Controllers.Api;

/// <summary>
/// Contrato <c>/api/v1</c>. Agregar un campo que el cliente puede ignorar no rompe a quien ya llama.
/// Quitar uno, o hacer que un estado signifique otra cosa, obliga a v2. La cookie no autentica acá:
/// el esquema de la ruta manda el JWT. Sin token, 401, no un redirect al login.
/// </summary>
[ApiController]
[Route("api/v1/jobs")]
public class JobsApiController : ControllerBase
{
    private readonly IJobBoard _board;
    private readonly HiringOptions _options;

    public JobsApiController(IJobBoard board, IOptions<HiringOptions> options)
    {
        _board = board;
        _options = options.Value;
    }

    [AllowAnonymous]
    [HttpGet]
    public Task<Page<JobCard>> List(string? q, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default)
    {
        var size = Math.Clamp(pageSize, 1, _options.MaxPageSize);
        var number = page < 1 ? 1 : page;
        return _board.SearchAsync(q, number, size, cancellationToken);
    }
}

[ApiController]
[Route("api/v1/applications")]
[Authorize]
public class ApplicationsApiController : ControllerBase
{
    private readonly ApplicationWorkflow _workflow;

    public ApplicationsApiController(ApplicationWorkflow workflow) => _workflow = workflow;

    /// <summary>
    /// POST porque repetirlo puede crear otra fila, y el índice único lo convierte en 409.
    /// No es la idempotencia del mensaje de la cola: acá la repetición es el cliente, no el broker.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Apply([FromBody] ApplyRequest request, CancellationToken cancellationToken)
    {
        var id = await _workflow.ApplyAsync(request.JobPostingId, User.GetUserId(), cancellationToken);
        return Created($"/api/v1/applications/{id}", new { id });
    }

    /// <summary>
    /// PUT del estado deseado. El mismo valor no duplica historia: <see cref="Application.MoveTo"/> no emite hecho.
    /// Un estado que no existe en el enum es 400. Un salto ilegal es 409. No son el mismo error.
    /// </summary>
    [HttpPut("{id:int}/status")]
    [Authorize(Policy = "Recruiter")]
    public async Task<IActionResult> Move(int id, [FromBody] MoveRequest request, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ApplicationStatus>(request.Status, out var status))
        {
            ModelState.AddModelError(nameof(request.Status), "El estado no existe.");
            return ValidationProblem(ModelState);
        }

        await _workflow.MoveAsync(id, status, User.GetUserId(), cancellationToken);
        return NoContent();
    }
}

public class ApplyRequest
{
    [Required]
    public int JobPostingId { get; set; }
}

public class MoveRequest
{
    [Required]
    public string? Status { get; set; }
}

[ApiController]
[Authorize]
[Route("api/v1/applications/mine")]
public class MyApplicationsApiController : ControllerBase
{
    private readonly AppDbContext _db;

    public MyApplicationsApiController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> Mine(CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var rows = await _db.Applications
            .Where(application => application.Candidate.UserId == userId)
            .Select(application => new
            {
                application.Id,
                application.JobPostingId,
                JobTitle = application.JobPosting.Title,
                Status = application.Status.ToString()
            })
            .ToListAsync(cancellationToken);
        return Ok(rows);
    }
}
