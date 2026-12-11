using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebApplication1.Data;
using WebApplication1.Hiring;
using WebApplication1.Identity;
using WebApplication1.ViewModels;

namespace WebApplication1.Controllers;

[Authorize(Roles = AppRoles.Candidate)]
public class ApplicationsController : Controller
{
    private readonly AppDbContext _db;

    public ApplicationsController(AppDbContext db) => _db = db;

    public async Task<IActionResult> Mine(CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var rows = await _db.Applications
            .Where(application => application.Candidate.UserId == userId)
            .Select(application => new ApplicationMineRow(
                application.Id,
                application.JobPosting.Title,
                application.Status,
                application.UpdatedAt))
            .ToListAsync(cancellationToken);
        return View(rows);
    }
}

public sealed record ApplicationMineRow(int Id, string Title, ApplicationStatus Status, DateTime UpdatedAt);
