using WebApplication1.Identity;

namespace WebApplication1.Hiring;

/// <summary>
/// El perfil no es el usuario de Identity. La cuenta autentica; el perfil es el candidato
/// que se postula y tiene un CV. Un admin puede no tener perfil, y por eso no aparece en el ranking.
/// <see cref="CvRelativePath"/> es una ruta interna. No sale en los DTO ni en el log:
/// con esa ruta, quien lee el JSON sabría dónde está el archivo en el disco del servidor.
/// </summary>
public class CandidateProfile
{
    public int Id { get; set; }

    public string UserId { get; set; } = "";

    public AppUser User { get; set; } = null!;

    public string DisplayName { get; set; } = "";

    public string? CvRelativePath { get; set; }

    public List<CandidateSkill> Skills { get; set; } = [];

    public List<Application> Applications { get; set; } = [];
}

public class CandidateSkill
{
    public int CandidateProfileId { get; set; }

    public CandidateProfile Candidate { get; set; } = null!;

    public int SkillId { get; set; }

    public Skill Skill { get; set; } = null!;
}
