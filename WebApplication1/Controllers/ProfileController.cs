using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebApplication1.Data;
using WebApplication1.Hiring;
using WebApplication1.Identity;
using WebApplication1.ViewModels;

namespace WebApplication1.Controllers;

[Authorize]
public class ProfileController : Controller
{
    private readonly AppDbContext _db;
    private readonly ICvStore _cvs;
    private readonly IAuthorizationService _authorization;

    public ProfileController(AppDbContext db, ICvStore cvs, IAuthorizationService authorization)
    {
        _db = db;
        _cvs = cvs;
        _authorization = authorization;
    }

    [Authorize(Roles = AppRoles.Candidate)]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var profile = await OwnProfile(cancellationToken);
        var skills = await _db.Skills.OrderBy(skill => skill.Name).ToListAsync(cancellationToken);
        var selected = profile.Skills.Select(skill => skill.SkillId).ToHashSet();
        return View(new ProfileFormViewModel
        {
            DisplayName = profile.DisplayName,
            SkillIds = selected.ToList(),
            HasCv = profile.CvRelativePath is not null,
            AvailableSkills = skills.Select(skill => new SkillChoice(skill.Id, skill.Name, selected.Contains(skill.Id))).ToList()
        });
    }

    [Authorize(Roles = AppRoles.Candidate)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(ProfileFormViewModel model, CancellationToken cancellationToken)
    {
        var profile = await OwnProfile(cancellationToken);
        if (!ModelState.IsValid)
        {
            model.HasCv = profile.CvRelativePath is not null;
            model.AvailableSkills = await Choices(model.SkillIds, cancellationToken);
            return View(model);
        }

        profile.DisplayName = model.DisplayName.Trim();
        var ids = model.SkillIds.Distinct().ToArray();
        var found = await _db.Skills.Where(skill => ids.Contains(skill.Id)).Select(skill => skill.Id).ToListAsync(cancellationToken);
        profile.Skills.Clear();
        foreach (var skillId in found)
            profile.Skills.Add(new CandidateSkill { SkillId = skillId });
        await _db.SaveChangesAsync(cancellationToken);
        TempData["Flash"] = "Perfil guardado.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = AppRoles.Candidate)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(2 * 1024 * 1024)]
    public async Task<IActionResult> Upload(IFormFile? cv, CancellationToken cancellationToken)
    {
        var profile = await OwnProfile(cancellationToken);
        if (cv is null || cv.Length == 0)
        {
            TempData["Flash"] = "Elegí un archivo.";
            return RedirectToAction(nameof(Index));
        }

        await using var stream = cv.OpenReadStream();
        profile.CvRelativePath = await _cvs.SaveAsync(profile.Id, cv.FileName, stream, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        TempData["Flash"] = "CV guardado.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Download(int? id, CancellationToken cancellationToken)
    {
        var profile = id is null
            ? await _db.CandidateProfiles.FirstOrDefaultAsync(candidate => candidate.UserId == User.GetUserId(), cancellationToken)
            : await _db.CandidateProfiles.FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (profile is null || profile.CvRelativePath is null)
            return NotFound();

        var allowed = await _authorization.AuthorizeAsync(User, profile, "ViewProfile");
        if (!allowed.Succeeded)
            return NotFound();

        var file = await _cvs.OpenAsync(profile.CvRelativePath, cancellationToken);
        if (file is null)
            return NotFound();

        return File(file.Content, file.ContentType, file.DownloadName);
    }

    private async Task<CandidateProfile> OwnProfile(CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var profile = await _db.CandidateProfiles.Include(candidate => candidate.Skills)
            .FirstOrDefaultAsync(candidate => candidate.UserId == userId, cancellationToken);
        if (profile is not null)
            return profile;

        profile = new CandidateProfile { UserId = userId, DisplayName = User.Identity?.Name ?? "Candidato" };
        _db.CandidateProfiles.Add(profile);
        await _db.SaveChangesAsync(cancellationToken);
        return profile;
    }

    private async Task<IReadOnlyList<SkillChoice>> Choices(IReadOnlyCollection<int> selected, CancellationToken cancellationToken)
    {
        var skills = await _db.Skills.OrderBy(skill => skill.Name).ToListAsync(cancellationToken);
        return skills.Select(skill => new SkillChoice(skill.Id, skill.Name, selected.Contains(skill.Id))).ToList();
    }
}
