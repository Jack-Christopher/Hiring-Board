using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using WebApplication1.Data;

namespace WebApplication1.Hiring;

/// <summary>
/// Escritura de postulaciones. Una sola razón para cambiar: las reglas de postular y mover.
/// No guarda el archivo, no arma el HTML y no elige el ranker. Después de <see cref="Application.MoveTo"/>
/// publica el hecho. Los handlers (auditoría, outbox, SignalR) no se nombran aquí. El webhook tampoco:
/// corre en el worker, que es el cuarto observador, porque un HTTP dentro de esta transacción
/// la dejaría abierta hasta que el otro servidor conteste.
/// </summary>
public sealed class ApplicationWorkflow
{
    private readonly AppDbContext _db;
    private readonly DomainEventDispatcher _events;
    private readonly TimeProvider _clock;
    private readonly CacheVersion _versions;
    private readonly ILogger<ApplicationWorkflow> _logger;

    public ApplicationWorkflow(
        AppDbContext db,
        DomainEventDispatcher events,
        TimeProvider clock,
        CacheVersion versions,
        ILogger<ApplicationWorkflow> logger)
    {
        _db = db;
        _events = events;
        _clock = clock;
        _versions = versions;
        _logger = logger;
    }

    public async Task<int> ApplyAsync(int jobPostingId, string userId, CancellationToken cancellationToken)
    {
        var profile = await _db.CandidateProfiles.FirstOrDefaultAsync(candidate => candidate.UserId == userId, cancellationToken)
            ?? throw new NotFoundException("Esta cuenta no tiene perfil de candidato.");
        var job = await _db.JobPostings.FirstOrDefaultAsync(posting => posting.Id == jobPostingId, cancellationToken)
            ?? throw new NotFoundException("La búsqueda no existe.");
        if (job.Status != JobPostingStatus.Publicada)
            throw new DomainRuleException("Esta búsqueda no acepta postulaciones.");
        if (job.ClosesOn is not null && job.ClosesOn < _clock.GetUtcNow().UtcDateTime)
            throw new DomainRuleException("Esta búsqueda ya cerró.");

        var application = new Application
        {
            JobPostingId = job.Id,
            CandidateProfileId = profile.Id,
            Status = ApplicationStatus.Postulada,
            UpdatedAt = _clock.GetUtcNow().UtcDateTime
        };
        _db.Applications.Add(application);

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            var evt = new ApplicationSubmitted(
                application.Id,
                job.Id,
                userId,
                Guid.NewGuid(),
                Activity.Current?.TraceId.ToString());
            await _events.PublishAsync(evt, afterCommit: false, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            await _events.PublishAsync(evt, afterCommit: true, cancellationToken);
        }
        catch (DbUpdateException exception) when (UniqueViolation.Is(exception))
        {
            throw new DuplicateApplicationException();
        }

        await _versions.BumpAsync(CacheVersion.Rank(job.Id), cancellationToken);
        _logger.LogInformation("Postulación {ApplicationId} creada para la búsqueda {JobPostingId}", application.Id, job.Id);
        return application.Id;
    }

    public async Task MoveAsync(int applicationId, ApplicationStatus next, string actorId, CancellationToken cancellationToken)
    {
        var application = await _db.Applications.FirstOrDefaultAsync(row => row.Id == applicationId, cancellationToken)
            ?? throw new NotFoundException("La postulación no existe.");

        var evt = application.MoveTo(next, actorId, _clock);
        if (evt is null)
        {
            _logger.LogInformation("Postulación {ApplicationId} ya estaba en {Status}", applicationId, next);
            return;
        }

        // La fila, la historia y el outbox confirman juntos. Si el proceso muere después del commit
        // y antes de hablar con RabbitMQ, la fila del outbox sigue y el sitio la publica al volver.
        // Sin la transacción, o se guarda el estado y nadie se entera, o se avisa de un estado que se revirtió.
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await _events.PublishAsync(evt, afterCommit: false, cancellationToken);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConcurrencyConflictException();
        }

        await _events.PublishAsync(evt, afterCommit: true, cancellationToken);
        await _versions.BumpAsync(CacheVersion.Rank(application.JobPostingId), cancellationToken);
        _logger.LogInformation(
            "Postulación {ApplicationId} de la búsqueda {JobPostingId} pasó a {Status}",
            application.Id,
            application.JobPostingId,
            application.Status);
    }

    public async Task<int> ScheduleInterviewAsync(int applicationId, DateTime scheduledAtUtc, string actorId, CancellationToken cancellationToken)
    {
        var application = await _db.Applications.FirstOrDefaultAsync(row => row.Id == applicationId, cancellationToken)
            ?? throw new NotFoundException("La postulación no existe.");
        if (application.Status != ApplicationStatus.Entrevista)
            throw new DomainRuleException("La entrevista se agenda cuando la postulación está en Entrevista.");

        var interview = new Interview { ApplicationId = application.Id, ScheduledAt = scheduledAtUtc };
        _db.Interviews.Add(interview);
        await _db.SaveChangesAsync(cancellationToken);
        await _versions.BumpAsync(CacheVersion.Rank(application.JobPostingId), cancellationToken);
        _logger.LogInformation("Entrevista {InterviewId} para la postulación {ApplicationId}", interview.Id, applicationId);
        return interview.Id;
    }
}

public sealed class JobPostingWorkflow
{
    private readonly AppDbContext _db;
    private readonly TimeProvider _clock;
    private readonly CacheVersion _versions;
    private readonly ILogger<JobPostingWorkflow> _logger;

    public JobPostingWorkflow(AppDbContext db, TimeProvider clock, CacheVersion versions, ILogger<JobPostingWorkflow> logger)
    {
        _db = db;
        _clock = clock;
        _versions = versions;
        _logger = logger;
    }

    public async Task<int> CreateAsync(JobDraft draft, IReadOnlyCollection<int> skillIds, CancellationToken cancellationToken)
    {
        var job = new JobPosting { CreatedAt = _clock.GetUtcNow().UtcDateTime };
        job.Describe(draft.Title, draft.Area, draft.Description, draft.SalaryMin, draft.SalaryMax, draft.Openings, draft.ClosesOn);
        await ReplaceSkills(job, skillIds, cancellationToken);
        _db.JobPostings.Add(job);
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Búsqueda {JobPostingId} creada en borrador", job.Id);
        return job.Id;
    }

    public async Task UpdateAsync(int id, JobDraft draft, IReadOnlyCollection<int> skillIds, CancellationToken cancellationToken)
    {
        var job = await _db.JobPostings.Include(posting => posting.Skills).FirstOrDefaultAsync(posting => posting.Id == id, cancellationToken)
            ?? throw new NotFoundException("La búsqueda no existe.");
        job.Describe(draft.Title, draft.Area, draft.Description, draft.SalaryMin, draft.SalaryMax, draft.Openings, draft.ClosesOn);
        await ReplaceSkills(job, skillIds, cancellationToken);
        await _db.SaveChangesAsync(cancellationToken);
        if (job.Status == JobPostingStatus.Publicada)
            await _versions.BumpAsync(CacheVersion.Jobs, cancellationToken);
        _logger.LogInformation("Búsqueda {JobPostingId} actualizada", job.Id);
    }

    public async Task PublishAsync(int id, CancellationToken cancellationToken)
    {
        var job = await _db.JobPostings.FirstOrDefaultAsync(posting => posting.Id == id, cancellationToken)
            ?? throw new NotFoundException("La búsqueda no existe.");
        job.Publish();
        await _db.SaveChangesAsync(cancellationToken);
        await _versions.BumpAsync(CacheVersion.Jobs, cancellationToken);
        _logger.LogInformation("Búsqueda {JobPostingId} publicada", job.Id);
    }

    public async Task CloseAsync(int id, CancellationToken cancellationToken)
    {
        var job = await _db.JobPostings.FirstOrDefaultAsync(posting => posting.Id == id, cancellationToken)
            ?? throw new NotFoundException("La búsqueda no existe.");
        job.Close();
        await _db.SaveChangesAsync(cancellationToken);
        await _versions.BumpAsync(CacheVersion.Jobs, cancellationToken);
        _logger.LogInformation("Búsqueda {JobPostingId} cerrada", job.Id);
    }

    public async Task WithdrawAsync(int id, CancellationToken cancellationToken)
    {
        var job = await _db.JobPostings.FirstOrDefaultAsync(posting => posting.Id == id, cancellationToken)
            ?? throw new NotFoundException("La búsqueda no existe.");
        job.Withdraw();
        await _db.SaveChangesAsync(cancellationToken);
        await _versions.BumpAsync(CacheVersion.Jobs, cancellationToken);
        _logger.LogInformation("Búsqueda {JobPostingId} retirada", job.Id);
    }

    private async Task ReplaceSkills(JobPosting job, IReadOnlyCollection<int> skillIds, CancellationToken cancellationToken)
    {
        var distinct = skillIds.Distinct().ToArray();
        var found = await _db.Skills.Where(skill => distinct.Contains(skill.Id)).Select(skill => skill.Id).ToListAsync(cancellationToken);
        if (found.Count != distinct.Length)
            throw new DomainRuleException("Hay una habilidad que no existe.");

        job.Skills.Clear();
        foreach (var skillId in found)
            job.Skills.Add(new JobPostingSkill { SkillId = skillId });
    }
}

public sealed record JobDraft(
    string Title,
    string Area,
    string Description,
    decimal SalaryMin,
    decimal SalaryMax,
    int Openings,
    DateTime? ClosesOn);

public static class UniqueViolation
{
    public static bool Is(DbUpdateException exception)
    {
        var message = exception.InnerException?.Message ?? "";
        return message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase)
            || message.Contains("duplicate", StringComparison.OrdinalIgnoreCase);
    }
}
