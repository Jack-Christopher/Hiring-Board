namespace WebApplication1.Hiring;

/// <summary>
/// State. Cada estado es un tipo que conoce sus salidas. El controller no arma
/// <c>if (status == Postulada)</c> para decidir el botón: le pregunta al estado.
/// Agregar un estado es un tipo nuevo en <see cref="For"/>. Si la regla quedara en
/// tres acciones, la tercera se olvida y Rechazada volvería a Contratada.
/// El <c>switch</c> de <see cref="For"/> solo une el número que guarda SQL con el tipo.
/// No es la regla de negocio: la regla está en <see cref="AllowedTargets"/>.
/// </summary>
public abstract class ApplicationState
{
    public abstract ApplicationStatus Status { get; }

    public abstract IReadOnlySet<ApplicationStatus> AllowedTargets { get; }

    public bool CanMoveTo(ApplicationStatus next) => AllowedTargets.Contains(next);

    public static ApplicationState For(ApplicationStatus status) => status switch
    {
        ApplicationStatus.Postulada => Postulada.Instance,
        ApplicationStatus.Screening => Screening.Instance,
        ApplicationStatus.Entrevista => Entrevista.Instance,
        ApplicationStatus.Oferta => Oferta.Instance,
        ApplicationStatus.Contratada => Contratada.Instance,
        ApplicationStatus.Rechazada => Rechazada.Instance,
        _ => throw new DomainRuleException("Estado de postulación desconocido.")
    };

    private sealed class Postulada : ApplicationState
    {
        public static readonly Postulada Instance = new();
        public override ApplicationStatus Status => ApplicationStatus.Postulada;
        public override IReadOnlySet<ApplicationStatus> AllowedTargets { get; } =
            new HashSet<ApplicationStatus> { ApplicationStatus.Screening, ApplicationStatus.Rechazada };
    }

    private sealed class Screening : ApplicationState
    {
        public static readonly Screening Instance = new();
        public override ApplicationStatus Status => ApplicationStatus.Screening;
        public override IReadOnlySet<ApplicationStatus> AllowedTargets { get; } =
            new HashSet<ApplicationStatus> { ApplicationStatus.Entrevista, ApplicationStatus.Rechazada };
    }

    private sealed class Entrevista : ApplicationState
    {
        public static readonly Entrevista Instance = new();
        public override ApplicationStatus Status => ApplicationStatus.Entrevista;
        public override IReadOnlySet<ApplicationStatus> AllowedTargets { get; } =
            new HashSet<ApplicationStatus> { ApplicationStatus.Oferta, ApplicationStatus.Rechazada };
    }

    private sealed class Oferta : ApplicationState
    {
        public static readonly Oferta Instance = new();
        public override ApplicationStatus Status => ApplicationStatus.Oferta;
        public override IReadOnlySet<ApplicationStatus> AllowedTargets { get; } =
            new HashSet<ApplicationStatus> { ApplicationStatus.Contratada, ApplicationStatus.Rechazada };
    }

    private sealed class Contratada : ApplicationState
    {
        public static readonly Contratada Instance = new();
        public override ApplicationStatus Status => ApplicationStatus.Contratada;
        public override IReadOnlySet<ApplicationStatus> AllowedTargets { get; } = new HashSet<ApplicationStatus>();
    }

    private sealed class Rechazada : ApplicationState
    {
        public static readonly Rechazada Instance = new();
        public override ApplicationStatus Status => ApplicationStatus.Rechazada;
        public override IReadOnlySet<ApplicationStatus> AllowedTargets { get; } = new HashSet<ApplicationStatus>();
    }
}
