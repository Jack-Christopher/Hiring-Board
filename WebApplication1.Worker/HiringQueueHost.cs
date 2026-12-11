using System.Text;
using System.Text.Json;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using WebApplication1.Hiring;
using WebApplication1.Messaging;
using WebApplication1.Worker.Consumers;

namespace WebApplication1.Worker;

/// <summary>
/// Escucha las dos colas. El reloj no vive acá: un broker caído no debe frenar el cierre por fecha.
/// Una transición ilegal se confirma y no vuelve a la cola. Reintentarla recibe el mismo no.
/// Un fallo de infraestructura se reencola una vez. La segunda vez se confirma y se deja en el log:
/// reencolar para siempre tapa la cola y el resto de los mensajes no avanza.
/// El cuerpo se copia antes de soltar el handler. En el cliente 7, esa memoria se libera al volver.
/// </summary>
public sealed class HiringQueueHost : BackgroundService
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly IConfiguration _configuration;
    private readonly ApplicationSubmittedConsumer _submitted;
    private readonly ApplicationStatusChangedConsumer _status;
    private readonly ILogger<HiringQueueHost> _logger;

    public HiringQueueHost(
        IConfiguration configuration,
        ApplicationSubmittedConsumer submitted,
        ApplicationStatusChangedConsumer status,
        ILogger<HiringQueueHost> logger)
    {
        _configuration = configuration;
        _submitted = submitted;
        _status = status;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ListenAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Se cortó la conexión con RabbitMQ. Reintento.");
                await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
            }
        }
    }

    private async Task ListenAsync(CancellationToken stoppingToken)
    {
        await using var connection = await RabbitTopology.CreateFactory(_configuration).CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
        await RabbitTopology.DeclareAsync(channel, stoppingToken);
        await channel.BasicQosAsync(0, 1, false, stoppingToken);

        var submitted = new AsyncEventingBasicConsumer(channel);
        submitted.ReceivedAsync += (_, delivery) => OnReceivedAsync(channel, delivery, HandleSubmittedAsync);
        var status = new AsyncEventingBasicConsumer(channel);
        status.ReceivedAsync += (_, delivery) => OnReceivedAsync(channel, delivery, HandleStatusAsync);

        await channel.BasicConsumeAsync(RabbitTopology.SubmittedQueue, autoAck: false, submitted, cancellationToken: stoppingToken);
        await channel.BasicConsumeAsync(RabbitTopology.StatusQueue, autoAck: false, status, cancellationToken: stoppingToken);
        _logger.LogInformation("Escuchando {Submitted} y {Status}", RabbitTopology.SubmittedQueue, RabbitTopology.StatusQueue);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private async Task OnReceivedAsync(IChannel channel, BasicDeliverEventArgs delivery, Func<ReadOnlyMemory<byte>, CancellationToken, Task> handle)
    {
        var body = delivery.Body.ToArray();
        try
        {
            await handle(body, CancellationToken.None);
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
        }
        catch (Exception exception) when (exception is IllegalTransitionException or DomainRuleException)
        {
            _logger.LogWarning(exception, "Regla de negocio. No se reintenta.");
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
        }
        catch (Exception exception)
        {
            if (delivery.Redelivered)
            {
                _logger.LogError(exception, "Segunda falla. Se confirma para no tapar la cola.");
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false);
                return;
            }

            _logger.LogWarning(exception, "Fallo de infraestructura. Vuelve a la cola una vez.");
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true);
        }
    }

    private async Task HandleSubmittedAsync(ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        var message = JsonSerializer.Deserialize<ApplicationSubmittedMessage>(body.Span, Json)
            ?? throw new InvalidOperationException("El mensaje de postulación no se pudo leer.");
        await _submitted.ProcessAsync(message, cancellationToken);
    }

    private async Task HandleStatusAsync(ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        var message = JsonSerializer.Deserialize<ApplicationStatusChangedMessage>(body.Span, Json)
            ?? throw new InvalidOperationException("El mensaje de estado no se pudo leer.");
        await _status.ProcessAsync(message, cancellationToken);
    }
}
