namespace WebApplication1.Hiring;

/// <summary>
/// Errores de dominio. El controller no los traduce uno por uno: <c>ApiProblemMiddleware</c>
/// elige el status HTTP. Un 400 es "el JSON está mal armado". Un 409 es "la regla no lo permite",
/// aunque el JSON haya pasado las anotaciones. Mezclarlos obliga al cliente a adivinar.
/// </summary>
public class NotFoundException : Exception
{
    public NotFoundException(string message) : base(message) { }
}

public class DomainRuleException : Exception
{
    public DomainRuleException(string message) : base(message) { }
}

public class IllegalTransitionException : DomainRuleException
{
    public IllegalTransitionException(ApplicationStatus from, ApplicationStatus to)
        : base($"No se puede pasar de {StatusText.For(from)} a {StatusText.For(to)}.")
    {
        From = from;
        To = to;
    }

    public ApplicationStatus From { get; }
    public ApplicationStatus To { get; }
}

public class DuplicateApplicationException : DomainRuleException
{
    public DuplicateApplicationException()
        : base("Ya existe una postulación tuya para esta búsqueda.")
    {
    }
}

public class ConcurrencyConflictException : DomainRuleException
{
    public ConcurrencyConflictException()
        : base("Otra persona actualizó esta postulación. Recarga el tablero y volvé a intentarlo.")
    {
    }
}
