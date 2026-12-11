namespace WebApplication1.Hiring;

/// <summary>
/// Hechos del dominio. No son la fila de SQL ni el mensaje de RabbitMQ.
/// El actor viaja en el hecho: un handler que leyera <c>HttpContext</c> no podría
/// correr en el worker, donde no hay petición. Quién movió la tarjeta es un dato, no un ambiente.
/// </summary>
public sealed record ApplicationSubmitted(
    int ApplicationId,
    int JobPostingId,
    string ActorId,
    Guid MessageId,
    string? TraceId);

public sealed record ApplicationStatusChanged(
    int ApplicationId,
    int JobPostingId,
    ApplicationStatus From,
    ApplicationStatus To,
    string ActorId,
    Guid MessageId,
    string? TraceId);

/// <summary>
/// Observer. El servicio que cambia el estado no nombra a la auditoría, a SignalR ni al outbox.
/// Publica el hecho y quien esté registrado reacciona. <see cref="AfterCommit"/> separa a los que
/// tienen que ver la misma transacción (auditoría, outbox) de los que solo tienen sentido si
/// el commit ocurrió (el hub). Avisar por socket antes del commit mostraría un cambio que después se revierte.
/// Un handler nuevo se registra en DI. No se abre este dispatcher ni el servicio de postulaciones.
/// </summary>
public interface IDomainEventHandler<in TEvent>
{
    bool AfterCommit { get; }

    Task HandleAsync(TEvent evt, CancellationToken cancellationToken);
}

public sealed class DomainEventDispatcher
{
    private readonly IServiceProvider _services;

    public DomainEventDispatcher(IServiceProvider services)
    {
        _services = services;
    }

    public async Task PublishAsync<TEvent>(TEvent evt, bool afterCommit, CancellationToken cancellationToken)
    {
        foreach (var handler in _services.GetServices<IDomainEventHandler<TEvent>>())
        {
            if (handler.AfterCommit != afterCommit)
                continue;

            await handler.HandleAsync(evt, cancellationToken);
        }
    }
}
