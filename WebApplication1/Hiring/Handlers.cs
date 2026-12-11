using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using WebApplication1.Data;
using WebApplication1.Hubs;
using WebApplication1.Messaging;

namespace WebApplication1.Hiring;

public sealed class ApplicationHistoryHandler :
    IDomainEventHandler<ApplicationStatusChanged>,
    IDomainEventHandler<ApplicationSubmitted>
{
    private readonly AppDbContext _db;
    private readonly TimeProvider _clock;

    public ApplicationHistoryHandler(AppDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public bool AfterCommit => false;

    public Task HandleAsync(ApplicationStatusChanged evt, CancellationToken cancellationToken)
    {
        _db.ApplicationHistories.Add(new ApplicationHistory
        {
            ApplicationId = evt.ApplicationId,
            From = evt.From,
            To = evt.To,
            ActorId = evt.ActorId,
            At = _clock.GetUtcNow().UtcDateTime
        });
        return Task.CompletedTask;
    }

    public Task HandleAsync(ApplicationSubmitted evt, CancellationToken cancellationToken)
    {
        _db.ApplicationHistories.Add(new ApplicationHistory
        {
            ApplicationId = evt.ApplicationId,
            From = null,
            To = ApplicationStatus.Postulada,
            ActorId = evt.ActorId,
            At = _clock.GetUtcNow().UtcDateTime
        });
        return Task.CompletedTask;
    }
}

/// <summary>
/// Deja el mensaje en <see cref="OutboxRow"/> al hacer <c>SaveChanges</c>. No abre un socket a RabbitMQ.
/// El contexto es el de la petición: la fila entra en la misma transacción que la postulación.
/// El despachador, en otro alcance, la lee después del commit.
/// </summary>
public sealed class OutboxHandler :
    IDomainEventHandler<ApplicationStatusChanged>,
    IDomainEventHandler<ApplicationSubmitted>
{
    private readonly AppDbContext _db;

    public OutboxHandler(AppDbContext db) => _db = db;

    public bool AfterCommit => false;

    public Task HandleAsync(ApplicationStatusChanged evt, CancellationToken cancellationToken) =>
        StoreAsync(new ApplicationStatusChangedMessage
        {
            MessageId = evt.MessageId,
            ApplicationId = evt.ApplicationId,
            JobPostingId = evt.JobPostingId,
            From = evt.From.ToString(),
            To = evt.To.ToString(),
            TraceId = evt.TraceId
        });

    public Task HandleAsync(ApplicationSubmitted evt, CancellationToken cancellationToken) =>
        StoreAsync(new ApplicationSubmittedMessage
        {
            MessageId = evt.MessageId,
            ApplicationId = evt.ApplicationId,
            JobPostingId = evt.JobPostingId,
            TraceId = evt.TraceId
        });

    private Task StoreAsync<T>(T message) where T : IIntegrationEvent
    {
        _db.OutboxRows.Add(new OutboxRow
        {
            MessageId = message.MessageId,
            TypeName = typeof(T).Name,
            Payload = JsonSerializer.Serialize(message),
            TraceId = message.TraceId,
            CreatedAt = DateTime.UtcNow
        });
        return Task.CompletedTask;
    }
}

/// <summary>
/// Corre después del commit. Si el socket falla, el cambio ya está guardado: no se revierte
/// una contratación porque una pantalla no estaba conectada. El tablero público no se suscribe.
/// Recargar esa página cada segundo escondería el problema y cargaría SQL sin que nadie haya cambiado nada.
/// </summary>
public sealed class PipelineNotifier :
    IDomainEventHandler<ApplicationStatusChanged>,
    IDomainEventHandler<ApplicationSubmitted>
{
    private readonly IHubContext<PipelineHub> _hub;
    private readonly ILogger<PipelineNotifier> _logger;

    public PipelineNotifier(IHubContext<PipelineHub> hub, ILogger<PipelineNotifier> logger)
    {
        _hub = hub;
        _logger = logger;
    }

    public bool AfterCommit => true;

    public Task HandleAsync(ApplicationStatusChanged evt, CancellationToken cancellationToken) =>
        SendAsync(evt.JobPostingId, "statusChanged", new { applicationId = evt.ApplicationId, status = evt.To.ToString() }, cancellationToken);

    public Task HandleAsync(ApplicationSubmitted evt, CancellationToken cancellationToken) =>
        SendAsync(evt.JobPostingId, "applicationAdded", new { applicationId = evt.ApplicationId }, cancellationToken);

    private async Task SendAsync(int jobPostingId, string method, object payload, CancellationToken cancellationToken)
    {
        try
        {
            await _hub.Clients.Group($"job-{jobPostingId}").SendAsync(method, payload, cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "No se pudo avisar al tablero de la búsqueda {JobPostingId}", jobPostingId);
        }
    }
}
