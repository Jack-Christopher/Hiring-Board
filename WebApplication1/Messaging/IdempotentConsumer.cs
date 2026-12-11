using Microsoft.EntityFrameworkCore;
using WebApplication1.Data;
using WebApplication1.Hiring;

namespace WebApplication1.Messaging;

/// <summary>
/// Template method. La secuencia es fija: ¿este mensaje ya se procesó?, si no, el trabajo, marcar el id.
/// El trabajo es abstracto. Copiar el <c>if</c> en cada consumidor es la forma en que el tercero se olvida
/// y el webhook se dispara dos veces. Heredar acá sí: el esqueleto es el mismo y solo cambia el medio.
/// El alcance se abre por mensaje. Este proceso es un singleton de fondo; si guardara un
/// <see cref="AppDbContext"/> en el constructor, todos los mensajes compartirían el mismo tracker
/// y el candidato de un mensaje aparecería en el siguiente. El scope se abre acá, a la vista,
/// porque el cliente de RabbitMQ no lo hace.
/// El id de traza que puso el sitio vuelve al log. Sin eso, la línea del worker no se puede unir al clic.
/// El log usa placeholders con nombre. Interpolar el mensaje arma un string distinto por cada id
/// y el buscador no puede agruparlos.
/// </summary>
public abstract class IdempotentConsumer<T> where T : class, IIntegrationEvent
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger _logger;

    protected IdempotentConsumer(IServiceScopeFactory scopes, ILogger logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    public async Task ProcessAsync(T message, CancellationToken cancellationToken)
    {
        using var _ = _logger.BeginScope(new Dictionary<string, object?>
        {
            ["TraceId"] = message.TraceId,
            ["MessageId"] = message.MessageId
        });

        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (await db.ProcessedMessages.AnyAsync(row => row.Id == message.MessageId, cancellationToken))
        {
            _logger.LogInformation("Mensaje {MessageId} ya estaba procesado", message.MessageId);
            return;
        }

        await HandleAsync(message, scope.ServiceProvider, cancellationToken);
        db.ProcessedMessages.Add(new Hiring.ProcessedMessage
        {
            Id = message.MessageId,
            ProcessedAt = DateTime.UtcNow
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (Hiring.UniqueViolation.Is(exception))
        {
            _logger.LogInformation("Mensaje {MessageId} lo cerró otra entrega", message.MessageId);
        }
    }

    protected abstract Task HandleAsync(T message, IServiceProvider services, CancellationToken cancellationToken);
}
