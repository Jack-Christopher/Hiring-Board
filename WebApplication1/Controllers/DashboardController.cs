using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WebApplication1.Data;
using WebApplication1.Hiring;
using WebApplication1.Identity;
using WebApplication1.Options;

namespace WebApplication1.Controllers;

[Authorize(Policy = "Recruiter")]
public class DashboardController : Controller
{
    private readonly HiringQueries _queries;
    private readonly AppDbContext _db;
    private readonly HiringOptions _options;

    public DashboardController(HiringQueries queries, AppDbContext db, IOptions<HiringOptions> options)
    {
        _queries = queries;
        _db = db;
        _options = options.Value;
    }

    public async Task<IActionResult> Index(int? jobId, int page = 1, CancellationToken cancellationToken = default)
    {
        var jobs = await _db.JobPostings.IgnoreQueryFilters()
            .OrderBy(job => job.Title)
            .Select(job => new DashboardJob(job.Id, job.Title))
            .ToListAsync(cancellationToken);
        var funnel = jobId is null ? [] : await _queries.FunnelAsync(jobId.Value, cancellationToken);
        var pageSize = Math.Clamp(_options.PageSize, 1, _options.MaxPageSize);
        var stalled = await _queries.StalledAsync(page, pageSize, _options.StaleDays, cancellationToken);
        return View(new DashboardView(jobs, jobId, funnel, stalled, _options.StaleDays));
    }
}

public sealed record DashboardJob(int Id, string Title);

public sealed record DashboardView(
    IReadOnlyList<DashboardJob> Jobs,
    int? JobId,
    IReadOnlyList<FunnelSlice> Funnel,
    Page<StalledJob> Stalled,
    int StaleDays);
