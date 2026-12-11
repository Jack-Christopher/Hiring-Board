using RabbitMQ.Client;
using WebApplication1.Hiring;

namespace WebApplication1.Messaging;

/// <summary>
/// El exchange es el tema. La routing key es el nombre del mensaje. La cola es la suscripción.
/// El publicador y el consumidor declaran lo mismo: declarar es idempotente.
/// Si solo publicáramos y la cola no existiera, el exchange topic tira el mensaje.
/// Dos workers que consumen la misma cola se reparten los mensajes (un grupo).
/// Otra cola, atada a la misma key, sería otro grupo y los dos ejecutarían el webhook.
/// </summary>
public static class RabbitTopology
{
    public const string Exchange = "hiring";

    public const string SubmittedQueue = "hiring.application-submitted";

    public const string StatusQueue = "hiring.application-status";

    public static ConnectionFactory CreateFactory(IConfiguration configuration)
    {
        return new ConnectionFactory
        {
            HostName = configuration["RabbitMQ:Host"] ?? "localhost",
            UserName = configuration["RabbitMQ:Username"] ?? "hiring",
            Password = configuration["RabbitMQ:Password"] ?? "",
            RequestedConnectionTimeout = TimeSpan.FromSeconds(3)
        };
    }

    public static async Task DeclareAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(
            Exchange,
            ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            arguments: null,
            passive: false,
            noWait: false,
            cancellationToken);

        await DeclareQueueAsync(channel, SubmittedQueue, nameof(ApplicationSubmittedMessage), cancellationToken);
        await DeclareQueueAsync(channel, StatusQueue, nameof(ApplicationStatusChangedMessage), cancellationToken);
    }

    private static async Task DeclareQueueAsync(IChannel channel, string queue, string routingKey, CancellationToken cancellationToken)
    {
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, arguments: null, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(queue, Exchange, routingKey, arguments: null, cancellationToken: cancellationToken);
    }
}
