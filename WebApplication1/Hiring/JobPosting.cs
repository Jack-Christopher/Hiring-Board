namespace WebApplication1.Hiring;

/// <summary>
/// Una búsqueda. Las reglas de salario, publicación y cierre están en los métodos,
/// no en el controller: es el mismo objeto si entra por el formulario o por un futuro cliente.
/// Tell, don't ask: quien llama dice <see cref="Publish"/> y no lee el estado para asignarlo después.
/// </summary>
public class JobPosting
{
    public int Id { get; set; }

    public string Title { get; set; } = "";

    public string Area { get; set; } = "";

    public string Description { get; set; } = "";

    public decimal SalaryMin { get; set; }

    public decimal SalaryMax { get; set; }

    public int Openings { get; set; }

    /// <summary>UTC. <c>datetime2</c> no guarda el Kind; el conversor de EF lo repone al leer.</summary>
    public DateTime? ClosesOn { get; set; }

    public JobPostingStatus Status { get; set; } = JobPostingStatus.Borrador;

    /// <summary>
    /// Borrado lógico. Un <c>DELETE</c> se llevaría las postulaciones o dejaría huérfana la historia.
    /// El filtro global esconde estas filas. El archivo del reclutador lo salta a propósito.
    /// </summary>
    public bool IsWithdrawn { get; set; }

    public DateTime CreatedAt { get; set; }

    public List<JobPostingSkill> Skills { get; set; } = [];

    public List<Application> Applications { get; set; } = [];

    public void Describe(string title, string area, string description, decimal salaryMin, decimal salaryMax, int openings, DateTime? closesOn)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainRuleException("El título es obligatorio.");
        if (salaryMax < salaryMin)
            throw new DomainRuleException("El salario máximo no puede ser menor que el mínimo.");
        if (openings < 1)
            throw new DomainRuleException("Tiene que haber al menos un puesto.");

        Title = title.Trim();
        Area = area.Trim();
        Description = description.Trim();
        SalaryMin = salaryMin;
        SalaryMax = salaryMax;
        Openings = openings;
        ClosesOn = closesOn;
    }

    public void Publish()
    {
        if (IsWithdrawn)
            throw new DomainRuleException("Una búsqueda retirada no se publica.");
        if (Status == JobPostingStatus.Cerrada)
            throw new DomainRuleException("Una búsqueda cerrada no vuelve a publicarse.");
        if (SalaryMax < SalaryMin)
            throw new DomainRuleException("El salario máximo no puede ser menor que el mínimo.");

        Status = JobPostingStatus.Publicada;
    }

    public void Close()
    {
        if (Status != JobPostingStatus.Publicada)
            throw new DomainRuleException("Solo una búsqueda publicada se cierra.");

        Status = JobPostingStatus.Cerrada;
    }

    public void Withdraw() => IsWithdrawn = true;
}

public class Skill
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public List<JobPostingSkill> Jobs { get; set; } = [];

    public List<CandidateSkill> Candidates { get; set; } = [];
}

public class JobPostingSkill
{
    public int JobPostingId { get; set; }

    public JobPosting JobPosting { get; set; } = null!;

    public int SkillId { get; set; }

    public Skill Skill { get; set; } = null!;
}
