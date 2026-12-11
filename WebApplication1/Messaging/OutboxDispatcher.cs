using System.Text;
using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;
using WebApplication1.Data;

namespace WebApplication1.Messaging;

/// <summary>
/// Saca del outbox lo que ya está confirmado en SQL y lo publica en RabbitMQ.
/// No corre dentro de la petición: la pantalla no espera al broker.
/// Si RabbitMQ no está, la fila queda con <see cref="OutboxRow.SentAt"/> vacío y el próximo tick lo reintenta.
/// El cliente no guarda el mensaje en memoria si la conexión se cae a mitad de un publish.
/// Por eso <see cref="OutboxRow.SentAt"/> se escribe después de que el broker confirma.
/// Dos procesos despachando a la vez pueden publicar dos veces. El consumidor es idempotente y eso no duplica el efecto.
/// </summary>
public sealed class OutboxDispatcher : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IConfiguration _configuration;
    private readonly ILogger<OutboxDispatcher> _logger;

    public OutboxDispatcher(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<OutboxDispatcher> logger)
    {
        _scopes = scopes;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DispatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "No se pudo entregar el outbox. Sigue en SQL.");
            }

            await timer.WaitForNextTickAsync(stoppingToken);
        }
    }

    private async Task DispatchAsync(CancellationToken cancellationToken)
    {
        await using var connection = await RabbitTopology.CreateFactory(_configuration).CreateConnectionAsync(cancellationToken);
        await using var channel = await connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
            cancellationToken);
        await RabbitTopology.DeclareAsync(channel, cancellationToken);

        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var pending = await db.OutboxRows
            .Where(row => row.SentAt == null && row.Attempts < 8)
            .OrderBy(row => row.Id)
            .Take(20)
            .ToListAsync(cancellationToken);

        foreach (var row in pending)
        {
            try
            {
                var props = new BasicProperties
                {
                    Persistent = true,
                    MessageId = row.MessageId.ToString(),
                    CorrelationId = row.TraceId,
                    Type = row.TypeName,
                    ContentType = "application/json"
                };
                await channel.BasicPublishAsync(
                    RabbitTopology.Exchange,
                    row.TypeName,
                    mandatory: false,
                    basicProperties: props,
                    body: Encoding.UTF8.GetBytes(row.Payload),
                    cancellationToken: cancellationToken);
                row.SentAt = DateTime.UtcNow;
                row.LastError = null;
            }
            catch (Exception exception)
            {
                row.Attempts++;
                row.LastError = exception.Message;
                _logger.LogWarning(exception, "Falló el envío del mensaje {MessageId}", row.MessageId);
            }
        }

        if (pending.Count > 0)
            await db.SaveChangesAsync(cancellationToken);
    }
}
