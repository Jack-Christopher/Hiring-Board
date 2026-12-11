using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WebApplication1.Data;
using WebApplication1.Hiring;
using WebApplication1.Identity;
using WebApplication1.Options;
using WebApplication1.ViewModels;

namespace WebApplication1.Controllers;

[Authorize(Policy = "Recruiter")]
public class PipelineController : Controller
{
    private readonly AppDbContext _db;
    private readonly ApplicationWorkflow _workflow;
    private readonly IRanking _ranking;
    private readonly IEnumerable<ICandidateRanker> _rankers;
    private readonly HiringQueries _queries;
    private readonly HiringOptions _options;

    public PipelineController(
        AppDbContext db,
        ApplicationWorkflow workflow,
        IRanking ranking,
        IEnumerable<ICandidateRanker> rankers,
        HiringQueries queries,
        IOptions<HiringOptions> options)
    {
        _db = db;
        _workflow = workflow;
        _ranking = ranking;
        _rankers = rankers;
        _queries = queries;
        _options = options.Value;
    }

    public async Task<IActionResult> Board(int id, string? rank, CancellationToken cancellationToken)
    {
        var job = await _db.JobPostings.IgnoreQueryFilters().FirstOrDefaultAsync(posting => posting.Id == id, cancellationToken);
        if (job is null)
            return NotFound();

        var cards = await _db.Applications
            .Where(application => application.JobPostingId == id)
            .Select(application => new PipelineCard(
                application.Id,
                application.Candidate.DisplayName,
                application.CandidateProfileId,
                application.Status))
            .ToListAsync(cancellationToken);

        var ranker = _rankers.FirstOrDefault(item => item.Name == rank) ?? _rankers.First();
        var ranked = await _ranking.RankAsync(id, ranker, cancellationToken);
        return View(new PipelineBoard(job.Id, job.Title, job.IsWithdrawn, cards, ranked, ranker.Name, _rankers.Select(item => item.Name).ToList()));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Move(int id, ApplicationStatus status, CancellationToken cancellationToken)
    {
        await _workflow.MoveAsync(id, status, User.GetUserId(), cancellationToken);
        TempData["Flash"] = "Estado actualizado.";
        var jobId = await _db.Applications.Where(application => application.Id == id).Select(application => application.JobPostingId).FirstAsync(cancellationToken);
        return RedirectToAction(nameof(Board), new { id = jobId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Interview(int id, InterviewFormViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            TempData["Flash"] = "La fecha de la entrevista no es válida.";
            return RedirectToAction(nameof(Candidate), new { id });
        }

        var utc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(model.ScheduledAt, DateTimeKind.Unspecified), TimeZoneInfo.Local);
        await _workflow.ScheduleInterviewAsync(id, utc, User.GetUserId(), cancellationToken);
        TempData["Flash"] = "Entrevista agendada.";
        var profileId = await _db.Applications.Where(application => application.Id == id).Select(application => application.CandidateProfileId).FirstAsync(cancellationToken);
        return RedirectToAction(nameof(Candidate), new { id = profileId });
    }

    public async Task<IActionResult> Candidate(int id, CancellationToken cancellationToken)
    {
        var detail = await _queries.CandidateAsync(id, cancellationToken);
        if (detail is null)
            return NotFound();
        ViewData["StaleDays"] = _options.StaleDays;
        return View(detail);
    }
}

public sealed record PipelineCard(int ApplicationId, string Name, int ProfileId, ApplicationStatus Status);

public sealed record PipelineBoard(
    int JobId,
    string Title,
    bool Withdrawn,
    IReadOnlyList<PipelineCard> Cards,
    IReadOnlyList<RankedCandidate> Ranked,
    string Ranker,
    IReadOnlyList<string> Rankers);
