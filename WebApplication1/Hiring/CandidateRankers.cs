namespace WebApplication1.Hiring;

/// <summary>
/// Strategy. Las dos formas de ordenar implementan lo mismo. La pantalla manda el nombre;
/// no hay un <c>if</c> dentro de la consulta. Ese if es el que se rompe cuando aparece la tercera regla,
/// porque alguien lo copia a medias. Un ranker nuevo es una clase y una línea en el registro de DI.
/// Devuelven <see cref="IQueryable{T}"/> y no una lista: el <c>OrderBy</c> sigue siendo SQL.
/// Si el ranker hiciera <c>ToList</c>, ordenaría en memoria y el comentario de "la consulta es SQL" sería falso.
/// </summary>
public interface ICandidateRanker
{
    string Name { get; }

    string Description { get; }

    IQueryable<RankedCandidate> Rank(IQueryable<CandidateProfile> candidates, int jobPostingId);
}

/// <summary>
/// Cruce de habilidades. El conteo es un <c>GroupBy</c> que EF puede bajar a SQL:
/// agrupa las habilidades del candidato que también pide la búsqueda. No se traen las personas
/// para contarlas en un diccionario. Quien no comparte ninguna queda en cero y sigue en la lista,
/// porque el cero es un resultado, no una ausencia.
/// </summary>
public sealed class SkillOverlapRanker : ICandidateRanker
{
    public string Name => "skills";

    public string Description => "Cruce de habilidades";

    public IQueryable<RankedCandidate> Rank(IQueryable<CandidateProfile> candidates, int jobPostingId) =>
        candidates
            .Select(candidate => new RankedCandidate
            {
                ProfileId = candidate.Id,
                DisplayName = candidate.DisplayName,
                Score = candidate.Skills.Count(skill => skill.Skill.Jobs.Any(job => job.JobPostingId == jobPostingId))
            })
            .OrderByDescending(candidate => candidate.Score)
            .ThenBy(candidate => candidate.DisplayName);
}

public sealed class RecentInterviewRanker : ICandidateRanker
{
    public string Name => "interviews";

    public string Description => "Entrevistas recientes";

    public IQueryable<RankedCandidate> Rank(IQueryable<CandidateProfile> candidates, int jobPostingId) =>
        candidates
            .Select(candidate => new RankedCandidate
            {
                ProfileId = candidate.Id,
                DisplayName = candidate.DisplayName,
                LatestInterview = candidate.Applications
                    .Where(application => application.JobPostingId == jobPostingId)
                    .SelectMany(application => application.Interviews)
                    .Max(interview => (DateTime?)interview.ScheduledAt)
            })
            .OrderByDescending(candidate => candidate.LatestInterview)
            .ThenBy(candidate => candidate.DisplayName);
}
