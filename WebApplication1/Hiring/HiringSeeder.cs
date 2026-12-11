using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using WebApplication1.Data;
using WebApplication1.Identity;

namespace WebApplication1.Hiring;

/// <summary>
/// Datos de ejemplo, solo porque lo llama el seeder de Development. Las contraseñas salen de la
/// configuración y no se escriben en el log. Si faltan, no se inventa una cuenta con una clave fija en código.
/// </summary>
public static class HiringSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var users = services.GetRequiredService<UserManager<AppUser>>();
        var configuration = services.GetRequiredService<IConfiguration>();
        var db = services.GetRequiredService<AppDbContext>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("HiringSeeder");

        var recruiter = await EnsureUserAsync(users, configuration, "Recruiter", AppRoles.Recruiter, logger);
        var candidate = await EnsureUserAsync(users, configuration, "Candidate", AppRoles.Candidate, logger);
        var second = await EnsureUserAsync(users, configuration, "Candidate", AppRoles.Candidate, logger, "candidate2@localhost");

        if (await db.Skills.AnyAsync())
            return;

        var csharp = new Skill { Name = "C#" };
        var sql = new Skill { Name = "SQL" };
        var interviews = new Skill { Name = "Entrevistas" };
        db.Skills.AddRange(csharp, sql, interviews);

        var open = new JobPosting
        {
            Title = "Desarrollador .NET",
            Area = "Producto",
            Description = "Construir el tablero de contratación y las consultas que lo alimentan.",
            SalaryMin = 4000,
            SalaryMax = 6000,
            Openings = 2,
            ClosesOn = DateTime.UtcNow.AddDays(30),
            Status = JobPostingStatus.Publicada,
            CreatedAt = DateTime.UtcNow
        };
        var draft = new JobPosting
        {
            Title = "Analista de datos",
            Area = "Datos",
            Description = "Borrador que todavía no se ve en el tablero público.",
            SalaryMin = 3000,
            SalaryMax = 4500,
            Openings = 1,
            Status = JobPostingStatus.Borrador,
            CreatedAt = DateTime.UtcNow
        };
        db.JobPostings.AddRange(open, draft);
        await db.SaveChangesAsync();

        db.Set<JobPostingSkill>().AddRange(
            new JobPostingSkill { JobPostingId = open.Id, SkillId = csharp.Id },
            new JobPostingSkill { JobPostingId = open.Id, SkillId = sql.Id });

        if (candidate is not null)
        {
            var profile = new CandidateProfile { UserId = candidate.Id, DisplayName = "Candidato de ejemplo" };
            db.CandidateProfiles.Add(profile);
            await db.SaveChangesAsync();
            db.Set<CandidateSkill>().AddRange(
                new CandidateSkill { CandidateProfileId = profile.Id, SkillId = csharp.Id },
                new CandidateSkill { CandidateProfileId = profile.Id, SkillId = sql.Id });
            var application = new Application
            {
                JobPostingId = open.Id,
                CandidateProfileId = profile.Id,
                Status = ApplicationStatus.Entrevista,
                UpdatedAt = DateTime.UtcNow.AddDays(-2)
            };
            db.Applications.Add(application);
            await db.SaveChangesAsync();
            db.Interviews.Add(new Interview { ApplicationId = application.Id, ScheduledAt = DateTime.UtcNow.AddDays(-1), Score = 4 });
            db.ApplicationHistories.Add(new ApplicationHistory
            {
                ApplicationId = application.Id,
                From = null,
                To = ApplicationStatus.Entrevista,
                ActorId = recruiter?.Id ?? candidate.Id,
                At = DateTime.UtcNow.AddDays(-2)
            });
        }

        if (second is not null)
        {
            var profile = new CandidateProfile { UserId = second.Id, DisplayName = "Segunda candidata" };
            db.CandidateProfiles.Add(profile);
            await db.SaveChangesAsync();
            db.Set<CandidateSkill>().Add(new CandidateSkill { CandidateProfileId = profile.Id, SkillId = sql.Id });
            db.Applications.Add(new Application
            {
                JobPostingId = open.Id,
                CandidateProfileId = profile.Id,
                Status = ApplicationStatus.Postulada,
                UpdatedAt = DateTime.UtcNow.AddDays(-10)
            });
        }

        await db.SaveChangesAsync();
        logger.LogInformation("Datos de contratación de ejemplo listos");
    }

    private static async Task<AppUser?> EnsureUserAsync(
        UserManager<AppUser> users,
        IConfiguration configuration,
        string section,
        string role,
        ILogger logger,
        string? emailOverride = null)
    {
        var email = emailOverride ?? configuration[$"{section}:Email"];
        var password = configuration[$"{section}:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogInformation("Sin {Section}:Email y contraseña no se crea esa cuenta", section);
            return null;
        }

        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded)
                throw new InvalidOperationException(string.Join("; ", created.Errors.Select(error => error.Description)));
            logger.LogInformation("Cuenta {Email} creada", email);
        }

        if (!await users.IsInRoleAsync(user, role))
        {
            var assigned = await users.AddToRoleAsync(user, role);
            if (!assigned.Succeeded)
                throw new InvalidOperationException(string.Join("; ", assigned.Errors.Select(error => error.Description)));
        }

        return user;
    }
}
