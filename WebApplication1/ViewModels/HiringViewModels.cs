using System.ComponentModel.DataAnnotations;

namespace WebApplication1.ViewModels;

public class JobFormViewModel : IValidatableObject
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "El título es obligatorio.")]
    [StringLength(120)]
    [Display(Name = "Título")]
    public string Title { get; set; } = "";

    [Required(ErrorMessage = "El área es obligatoria.")]
    [StringLength(80)]
    [Display(Name = "Área")]
    public string Area { get; set; } = "";

    [Required(ErrorMessage = "La descripción es obligatoria.")]
    [StringLength(4000)]
    [Display(Name = "Descripción")]
    public string Description { get; set; } = "";

    [Range(0, 100000000)]
    [Display(Name = "Salario mínimo")]
    public decimal SalaryMin { get; set; }

    [Range(0, 100000000)]
    [Display(Name = "Salario máximo")]
    public decimal SalaryMax { get; set; }

    [Range(1, 100)]
    [Display(Name = "Puestos")]
    public int Openings { get; set; } = 1;

    [Display(Name = "Cierra")]
    public DateTime? ClosesOn { get; set; }

    public List<int> SkillIds { get; set; } = [];

    public IReadOnlyList<SkillChoice> AvailableSkills { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (SalaryMax < SalaryMin)
            yield return new ValidationResult(
                "El máximo no puede ser menor que el mínimo.",
                [nameof(SalaryMax), nameof(SalaryMin)]);
    }
}

public sealed record SkillChoice(int Id, string Name, bool Selected);

public class ProfileFormViewModel
{
    [Required]
    [StringLength(120)]
    public string DisplayName { get; set; } = "";

    public List<int> SkillIds { get; set; } = [];

    public IReadOnlyList<SkillChoice> AvailableSkills { get; set; } = [];

    public bool HasCv { get; set; }
}

public class InterviewFormViewModel
{
    [Required]
    public DateTime ScheduledAt { get; set; }
}
