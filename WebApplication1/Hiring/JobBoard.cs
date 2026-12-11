using Microsoft.EntityFrameworkCore;
using WebApplication1.Data;

namespace WebApplication1.Hiring;

/// <summary>
/// Lectura del tablero. Chica a propósito: no publica, no rankea, no guarda el CV.
/// Una interfaz con veinte métodos obliga a implementar los que no usás (segregación).
/// </summary>
public interface IJobBoard
{
    Task<Page<JobCard>> SearchAsync(string? query, int page, int pageSize, CancellationToken cancellationToken);
}

public sealed class SqlJobBoard : IJobBoard
{
    private readonly AppDbContext _db;
    private readonly TimeProvider _clock;

    public SqlJobBoard(AppDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<Page<JobCard>> SearchAsync(string? query, int page, int pageSize, CancellationToken cancellationToken)
    {
        page = page < 1 ? 1 : page;
        var spec = new PublishedJob()
            .And(new StillOpen(_clock.GetUtcNow().UtcDateTime))
            .And(new TitleContains(query));
        var jobs = _db.JobPostings.Where(spec);
        var total = await jobs.CountAsync(cancellationToken);

        // Offset. Si alguien publica una búsqueda entre la página 1 y la 2, un ítem se repite o se salta.
        // La alternativa estable es "los siguientes después de este id". El tablero es chico y el contrato
        // que se pregunta en una entrevista es página, tamaño y tope. El tope lo aplica quien llama.
        var items = await jobs
            .OrderByDescending(job => job.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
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
            .ToListAsync(cancellationToken);

        return new Page<JobCard>(items, page, pageSize, total);
    }
}

/// <summary>
/// Decorator. Envuelve <see cref="IJobBoard"/>; no hereda de <see cref="SqlJobBoard"/>.
/// Heredar copiaría el SQL o lo dejaría protegido para que la subclase lo vea. La consulta no sabe
/// que hay Redis. Composición: el decorador tiene la consulta, no es una consulta con caché pegada.
/// Heredar sí corresponde en el consumidor, porque el esqueleto (¿ya se procesó?, trabajar, marcar) es el mismo
/// y lo que cambia es el medio. Acá lo que cambia es un paso alrededor, no el algoritmo.
/// El controller pide <see cref="IJobBoard"/>. El registro de DI le da esta clase, y esta clase pide la de SQL.
/// </summary>
public sealed class CachedJobBoard : IJobBoard
{
    private readonly IJobBoard _inner;
    private readonly CacheAside _cache;
    private readonly CacheVersion _versions;

    public CachedJobBoard(IJobBoard inner, CacheAside cache, CacheVersion versions)
    {
        _inner = inner;
        _cache = cache;
        _versions = versions;
    }

    public async Task<Page<JobCard>> SearchAsync(string? query, int page, int pageSize, CancellationToken cancellationToken)
    {
        var version = await _versions.CurrentAsync(CacheVersion.Jobs, cancellationToken);
        var key = $"jobs:v{version}:p{page}:s{pageSize}:q:{query?.Trim().ToLowerInvariant()}";
        return await _cache.GetOrCreateAsync(key, token => _inner.SearchAsync(query, page, pageSize, token), cancellationToken);
    }
}

public interface IRanking
{
    Task<IReadOnlyList<RankedCandidate>> RankAsync(int jobPostingId, ICandidateRanker ranker, CancellationToken cancellationToken);
}

public sealed class SqlRanking : IRanking
{
    private readonly HiringQueries _queries;

    public SqlRanking(HiringQueries queries) => _queries = queries;

    public Task<IReadOnlyList<RankedCandidate>> RankAsync(int jobPostingId, ICandidateRanker ranker, CancellationToken cancellationToken) =>
        _queries.RankAsync(jobPostingId, ranker, cancellationToken);
}

public sealed class CachedRanking : IRanking
{
    private readonly IRanking _inner;
    private readonly CacheAside _cache;
    private readonly CacheVersion _versions;

    public CachedRanking(IRanking inner, CacheAside cache, CacheVersion versions)
    {
        _inner = inner;
        _cache = cache;
        _versions = versions;
    }

    public async Task<IReadOnlyList<RankedCandidate>> RankAsync(
        int jobPostingId,
        ICandidateRanker ranker,
        CancellationToken cancellationToken)
    {
        var version = await _versions.CurrentAsync(CacheVersion.Rank(jobPostingId), cancellationToken);
        var key = $"rank:v{version}:job:{jobPostingId}:by:{ranker.Name}";
        return await _cache.GetOrCreateAsync(
            key,
            token => _inner.RankAsync(jobPostingId, ranker, token),
            cancellationToken);
    }
}
