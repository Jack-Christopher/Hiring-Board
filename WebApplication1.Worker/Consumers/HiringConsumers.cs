using WebApplication1.Extensions;
using WebApplication1.Hiring;

namespace WebApplication1.Worker.Consumers;

/// <summary>
/// Marca el aviso de "recibimos la postulación" una sola vez. El segundo delivery encuentra
/// el id en ProcessedMessages y no vuelve a escribir <see cref="Application.IntakeRecordedAt"/>.
/// </summary>
public sealed class ApplicationSubmittedConsumer : WebApplication1.Messaging.IdempotentConsumer<ApplicationSubmittedMessage>
{
    public ApplicationSubmittedConsumer(IServiceScopeFactory scopes, ILogger<ApplicationSubmittedConsumer> logger)
        : base(scopes, logger)
    {
    }

    protected override async Task HandleAsync(ApplicationSubmittedMessage message, IServiceProvider services, CancellationToken cancellationToken)
    {
        var db = services.GetRequiredService<WebApplication1.Data.AppDbContext>();
        var logger = services.GetRequiredService<ILogger<ApplicationSubmittedConsumer>>();
        var application = await db.Applications.FindAsync([message.ApplicationId], cancellationToken);
        if (application is null)
        {
            logger.LogWarning("Postulación {ApplicationId} no está en la base", message.ApplicationId);
            return;
        }

        application.IntakeRecordedAt = DateTime.UtcNow;
        logger.LogInformation("Postulación {ApplicationId} marcada como recibida", message.ApplicationId);
    }
}

/// <summary>
/// El cuarto observador. No está en el sitio: un HTTP dentro de la transacción la dejaría abierta
/// hasta que el otro servidor conteste, y un fallo no se reintentaría solo. El servicio que llama
/// a MoveTo no nombra esta clase. Agregar otro aviso es registrar otro handler en este proceso.
/// El reintento de afuera ignora la transición ilegal: reintentarla no la vuelve legal.
/// </summary>
public sealed class ApplicationStatusChangedConsumer : WebApplication1.Messaging.IdempotentConsumer<ApplicationStatusChangedMessage>
{
    public ApplicationStatusChangedConsumer(IServiceScopeFactory scopes, ILogger<ApplicationStatusChangedConsumer> logger)
        : base(scopes, logger)
    {
    }

    protected override async Task HandleAsync(ApplicationStatusChangedMessage message, IServiceProvider services, CancellationToken cancellationToken)
    {
        var logger = services.GetRequiredService<ILogger<ApplicationStatusChangedConsumer>>();
        logger.LogInformation(
            "Cambio de la postulación {ApplicationId} en la búsqueda {JobPostingId} hacia {Status}",
            message.ApplicationId,
            message.JobPostingId,
            message.To);

        if (message.To != nameof(ApplicationStatus.Contratada))
            return;

        var webhook = services.GetRequiredService<HiredWebhook>();
        await webhook.NotifyAsync(message.ApplicationId, cancellationToken);
    }
}
