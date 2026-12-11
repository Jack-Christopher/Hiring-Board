namespace WebApplication1.Messaging;

/// <summary>
/// El sitio solo publica. El worker consume. El cliente es <c>RabbitMQ.Client</c>, Apache-2.0:
/// abre la conexión y no pide licencia. MassTransit 9 no arranca sin una clave comercial.
/// <c>Publish</c> de verdad ocurre en <see cref="OutboxDispatcher"/>, después del commit.
/// Sin host configurado no se registra el despachador: los tests no necesitan un broker.
/// </summary>
public static class BusRegistration
{
    public static void AddHiringPublisher(IServiceCollection services, IConfiguration configuration)
    {
        if (string.IsNullOrWhiteSpace(configuration["RabbitMQ:Host"]))
            return;

        services.AddHostedService<OutboxDispatcher>();
    }
}
