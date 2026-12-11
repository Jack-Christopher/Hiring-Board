using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebApplication1.Data;
using WebApplication1.Hiring;
using WebApplication1.ViewModels;

namespace WebApplication1.Controllers;

[Authorize(Policy = "Recruiter")]
public class RecruiterController : Controller
{
    private readonly AppDbContext _db;
    private readonly JobPostingWorkflow _jobs;

    public RecruiterController(AppDbContext db, JobPostingWorkflow jobs)
    {
        _db = db;
        _jobs = jobs;
    }

    public async Task<IActionResult> Jobs(CancellationToken cancellationToken)
    {
        var jobs = await _db.JobPostings
            .IgnoreQueryFilters()
            .OrderByDescending(job => job.CreatedAt)
            .Select(job => new RecruiterJobRow(job.Id, job.Title, job.Status, job.IsWithdrawn, job.Applications.Count))
            .ToListAsync(cancellationToken);
        return View(jobs);
    }

    public async Task<IActionResult> Edit(int? id, CancellationToken cancellationToken)
    {
        var skills = await _db.Skills.OrderBy(skill => skill.Name).ToListAsync(cancellationToken);
        if (id is null)
            return View(Form(null, skills, []));

        var job = await _db.JobPostings.IgnoreQueryFilters().Include(posting => posting.Skills)
            .FirstOrDefaultAsync(posting => posting.Id == id, cancellationToken);
        if (job is null)
            return NotFound();

        return View(Form(job, skills, job.Skills.Select(skill => skill.SkillId).ToHashSet()));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(JobFormViewModel model, CancellationToken cancellationToken)
    {
        var skills = await _db.Skills.OrderBy(skill => skill.Name).ToListAsync(cancellationToken);
        model.SkillIds ??= [];
        model.AvailableSkills = skills.Select(skill => new SkillChoice(skill.Id, skill.Name, model.SkillIds.Contains(skill.Id))).ToList();
        if (!ModelState.IsValid)
            return View(model);

        var draft = new JobDraft(model.Title, model.Area, model.Description, model.SalaryMin, model.SalaryMax, model.Openings, model.ClosesOn);
        if (model.Id is null)
        {
            var created = await _jobs.CreateAsync(draft, model.SkillIds, cancellationToken);
            TempData["Flash"] = "Búsqueda creada.";
            return RedirectToAction(nameof(Edit), new { id = created });
        }

        await _jobs.UpdateAsync(model.Id.Value, draft, model.SkillIds, cancellationToken);
        TempData["Flash"] = "Búsqueda guardada.";
        return RedirectToAction(nameof(Edit), new { id = model.Id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(int id, CancellationToken cancellationToken)
    {
        await _jobs.PublishAsync(id, cancellationToken);
        TempData["Flash"] = "Búsqueda publicada.";
        return RedirectToAction(nameof(Jobs));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Close(int id, CancellationToken cancellationToken)
    {
        await _jobs.CloseAsync(id, cancellationToken);
        TempData["Flash"] = "Búsqueda cerrada.";
        return RedirectToAction(nameof(Jobs));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Withdraw(int id, CancellationToken cancellationToken)
    {
        await _jobs.WithdrawAsync(id, cancellationToken);
        TempData["Flash"] = "Búsqueda retirada del listado.";
        return RedirectToAction(nameof(Jobs));
    }

    private static JobFormViewModel Form(JobPosting? job, List<Skill> skills, HashSet<int> selected) => new()
    {
        Id = job?.Id,
        Title = job?.Title ?? "",
        Area = job?.Area ?? "",
        Description = job?.Description ?? "",
        SalaryMin = job?.SalaryMin ?? 0,
        SalaryMax = job?.SalaryMax ?? 0,
        Openings = job?.Openings ?? 1,
        ClosesOn = job?.ClosesOn,
        SkillIds = selected.ToList(),
        AvailableSkills = skills.Select(skill => new SkillChoice(skill.Id, skill.Name, selected.Contains(skill.Id))).ToList()
    };
}

public sealed record RecruiterJobRow(int Id, string Title, JobPostingStatus Status, bool Withdrawn, int Applications);
