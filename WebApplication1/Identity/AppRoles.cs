namespace WebApplication1.Identity;

/// <summary>
/// Admin lo crea el arranque en Development. Candidate es quien se registra.
/// Recruiter también sale del seeder de Development, no del formulario: nadie se anota solo como reclutador.
/// User queda creado para una base que venga del curso anterior. Las cuentas nuevas no lo usan.
/// </summary>
public static class AppRoles
{
    public const string Admin = "Admin";

    public const string User = "User";

    public const string Candidate = "Candidate";

    public const string Recruiter = "Recruiter";
}
