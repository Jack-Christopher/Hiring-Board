using Microsoft.EntityFrameworkCore;
using WebApplication1.Data;

namespace WebApplication1.Hiring;

/// <summary>
/// CQS de lectura. Este tipo no llama a <c>SaveChanges</c>. Escribir pasa por
/// <see cref="ApplicationWorkflow"/> y <see cref="JobPostingWorkflow"/>. Si una consulta guardara,
/// un GET dejaría de ser seguro y una caché de ese GET repetiría el efecto.
/// Las proyecciones son DTO. Devolver la entidad arrastra la ruta del CV y el grafo entero.
/// </summary>
public sealed class HiringQueries
{
    private readonly AppDbContext _db;
    private readonly TimeProvider _clock;

    public HiringQueries(AppDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<JobCard?> FindOpenAsync(int id, CancellationToken cancellationToken)
    {
        var spec = new PublishedJob().And(new StillOpen(_clock.GetUtcNow().UtcDateTime));
        return await _db.JobPostings
            .Where(spec)
            .Where(job => job.Id == id)
            .Select(job => new JobCard
            {
                Id = job.Id,
                Title = job.Title,
                Area = job.Area,
                Description = job.Description,
                SalaryMin = job.SalaryMin,
                SalaryMax = job.SalaryMax,
                Openings = job.Openings,
                ClosesOn = job.ClosesOn,
                Skills = job.Skills.Select(skill => skill.Skill.Name).ToList()
            })
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<int> CountOpenAsync(CancellationToken cancellationToken)
    {
        var spec = new PublishedJob().And(new StillOpen(_clock.GetUtcNow().UtcDateTime));
        return _db.JobPostings.Where(spec).CountAsync(cancellationToken);
    }

    /// <summary>
    /// El <c>GroupBy</c> está antes de materializar. Si se hiciera <c>ToList</c> y después
    /// <c>GroupBy</c>, EF traería todas las postulaciones y contaría en el proceso.
    /// En una entrevista: "el GroupBy se queda en SQL si nadie lo corta con un ToList".
    /// </summary>
    public async Task<IReadOnlyList<FunnelSlice>> FunnelAsync(int jobPostingId, CancellationToken cancellationToken)
    {
        return await _db.Applications
            .Where(application => application.JobPostingId == jobPostingId)
            .GroupBy(application => application.Status)
            .Select(group => new FunnelSlice { Status = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RankedCandidate>> RankAsync(
        int jobPostingId,
        ICandidateRanker ranker,
        CancellationToken cancellationToken)
    {
        var applied = _db.CandidateProfiles
            .Where(profile => profile.Applications.Any(application => application.JobPostingId == jobPostingId));

        return await ranker.Rank(applied, jobPostingId).Take(50).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// La especificación combinada reemplaza un Where largo copiado en el tablero y en el inicio.
    /// La paginación usa offset a propósito, y miente si entra una fila entre la página 1 y la 2.
    /// Para este listado alcanza. Un <c>pageSize</c> de un millón no: se corta en el tope.
    /// </summary>
    public async Task<Page<StalledJob>> StalledAsync(int page, int pageSize, int staleDays, CancellationToken cancellationToken)
    {
        page = page < 1 ? 1 : page;
        var cutoff = _clock.GetUtcNow().UtcDateTime.AddDays(-staleDays);
        var spec = new PublishedJob().And(new HasStalledApplication(cutoff));
        var query = _db.JobPostings.Where(spec);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(job => job.Title)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(job => new StalledJob
            {
                Id = job.Id,
                Title = job.Title,
                StalledCount = job.Applications.Count(application =>
                    application.Status != ApplicationStatus.Contratada
                    && application.Status != ApplicationStatus.Rechazada
                    && application.UpdatedAt < cutoff)
            })
            .ToListAsync(cancellationToken);

        return new Page<StalledJob>(items, page, pageSize, total);
    }

    /// <summary>
    /// <c>AsSplitQuery</c> parte el include de dos colecciones (habilidades y postulaciones).
    /// En una sola consulta SQL, cada habilidad se repite por cada postulación: el producto cartesiano.
    /// Partir cuesta un viaje más y evita esa multiplicación. Una sola colección no justifica el corte:
    /// un join chico es más barato que dos idas.
    /// </summary>
    public async Task<CandidateDetail?> CandidateAsync(int profileId, CancellationToken cancellationToken)
    {
        var profile = await _db.CandidateProfiles
            .AsSplitQuery()
            .Include(candidate => candidate.Skills).ThenInclude(skill => skill.Skill)
            .Include(candidate => candidate.Applications).ThenInclude(application => application.JobPosting)
            .Include(candidate => candidate.Applications).ThenInclude(application => application.History)
            .Include(candidate => candidate.Applications).ThenInclude(application => application.Interviews)
            .FirstOrDefaultAsync(candidate => candidate.Id == profileId, cancellationToken);

        if (profile is null)
            return null;

        return new CandidateDetail
        {
            ProfileId = profile.Id,
            DisplayName = profile.DisplayName,
            HasCv = profile.CvRelativePath is not null,
            Skills = profile.Skills.Select(skill => skill.Skill.Name).OrderBy(name => name).ToList(),
            Applications = profile.Applications.Select(application => new CandidateApplicationRow
            {
                ApplicationId = application.Id,
                JobTitle = application.JobPosting.Title,
                Status = application.Status,
                History = application.History
                    .OrderBy(row => row.At)
                    .Select(row => new HistoryRow { From = row.From, To = row.To, At = row.At })
                    .ToList(),
                Interviews = application.Interviews.Select(interview => interview.ScheduledAt).OrderBy(date => date).ToList()
            }).ToList()
        };
    }
}
