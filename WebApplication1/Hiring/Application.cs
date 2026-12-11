using System.Diagnostics;

namespace WebApplication1.Hiring;

/// <summary>
/// Una postulación. <see cref="MoveTo"/> es el único lugar que cambia <see cref="Status"/>.
/// Decile al objeto: el controller no lee el estado, arma un if y asigna otro.
/// Si el destino es el mismo, devuelve null y no hay hecho: un PUT repetido no duplica la historia.
/// Eso es otra idempotencia que la de la cola. La cola puede entregar dos veces un mensaje;
/// el PUT repite la intención del usuario. Las dos se resuelven en sitios distintos.
/// <see cref="RowVersion"/> es el token de concurrencia. Dos reclutadores pueden leer la misma fila;
/// el segundo <c>SaveChanges</c> falla porque el token ya no coincide. Sin la columna, el segundo pisa al primero.
/// </summary>
public class Application
{
    public int Id { get; set; }

    public int JobPostingId { get; set; }

    public JobPosting JobPosting { get; set; } = null!;

    public int CandidateProfileId { get; set; }

    public CandidateProfile Candidate { get; set; } = null!;

    public ApplicationStatus Status { get; set; } = ApplicationStatus.Postulada;

    public DateTime UpdatedAt { get; set; }

    /// <summary>Lo marca el consumidor, una sola vez. El segundo delivery lo encuentra y no lo reescribe.</summary>
    public DateTime? IntakeRecordedAt { get; set; }

    public byte[] RowVersion { get; set; } = null!;

    public List<ApplicationHistory> History { get; set; } = [];

    public List<Interview> Interviews { get; set; } = [];

    public ApplicationStatusChanged? MoveTo(ApplicationStatus next, string actorId, TimeProvider clock)
    {
        if (Status == next)
            return null;

        var state = ApplicationState.For(Status);
        if (!state.CanMoveTo(next))
            throw new IllegalTransitionException(Status, next);

        var from = Status;
        Status = next;
        UpdatedAt = clock.GetUtcNow().UtcDateTime;
        return new ApplicationStatusChanged(
            Id,
            JobPostingId,
            from,
            next,
            actorId,
            Guid.NewGuid(),
            Activity.Current?.TraceId.ToString());
    }
}

public class Interview
{
    public int Id { get; set; }

    public int ApplicationId { get; set; }

    public Application Application { get; set; } = null!;

    public DateTime ScheduledAt { get; set; }

    public int? Score { get; set; }
}

/// <summary>
/// Auditoría de negocio. Se inserta, no se actualiza. El log se rota y no es una respuesta
/// que el reclutador pueda mostrar; esta fila sí. Si se borrara al rechazar, no quedaría
/// quién rechazó. Por eso la búsqueda se retira con una marca y no con un DELETE en cascada.
/// </summary>
public class ApplicationHistory
{
    public long Id { get; set; }

    public int ApplicationId { get; set; }

    public Application Application { get; set; } = null!;

    public ApplicationStatus? From { get; set; }

    public ApplicationStatus To { get; set; }

    public string ActorId { get; set; } = "";

    public DateTime At { get; set; }
}

/// <summary>
/// Idempotencia del consumidor. La cola promete al menos una vez, no exactamente una.
/// La clave es el id del mensaje. Un índice único gana la carrera si dos entregas pasan el SELECT a la vez:
/// la segunda no puede insertar y se considera ya hecha.
/// </summary>
public class ProcessedMessage
{
    public Guid Id { get; set; }

    public DateTime ProcessedAt { get; set; }
}
