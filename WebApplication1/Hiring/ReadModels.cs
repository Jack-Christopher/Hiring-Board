namespace WebApplication1.Hiring;

/// <summary>
/// Lo que sale hacia la pantalla y hacia el JSON. No es la entidad: no trae la ruta del CV,
/// ni el hash de la contraseña, ni el token de concurrencia. Devolver el hash "porque es hash"
/// sigue siendo un fallo: con el hash se puede atacar la clave offline. La ruta del archivo
/// dice dónde buscarlo en el servidor. El log de este proyecto tampoco escribe esos dos datos.
/// </summary>
public sealed class JobCard
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Area { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal SalaryMin { get; set; }
    public decimal SalaryMax { get; set; }
    public int Openings { get; set; }
    public DateTime? ClosesOn { get; set; }
    public IReadOnlyList<string> Skills { get; set; } = [];
}

public sealed record Page<T>(IReadOnlyList<T> Items, int PageNumber, int PageSize, int Total);

public sealed class RankedCandidate
{
    public int ProfileId { get; set; }
    public string DisplayName { get; set; } = "";
    public int Score { get; set; }
    public DateTime? LatestInterview { get; set; }
}

public sealed class FunnelSlice
{
    public ApplicationStatus Status { get; set; }
    public int Count { get; set; }
}

public sealed class StalledJob
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public int StalledCount { get; set; }
}

public sealed class CandidateDetail
{
    public int ProfileId { get; set; }
    public string DisplayName { get; set; } = "";
    public bool HasCv { get; set; }
    public IReadOnlyList<string> Skills { get; set; } = [];
    public IReadOnlyList<CandidateApplicationRow> Applications { get; set; } = [];
}

public sealed class CandidateApplicationRow
{
    public int ApplicationId { get; set; }
    public string JobTitle { get; set; } = "";
    public ApplicationStatus Status { get; set; }
    public IReadOnlyList<HistoryRow> History { get; set; } = [];
    public IReadOnlyList<DateTime> Interviews { get; set; } = [];
}

public sealed class HistoryRow
{
    public ApplicationStatus? From { get; set; }
    public ApplicationStatus To { get; set; }
    public DateTime At { get; set; }
}
