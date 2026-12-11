namespace WebApplication1.Hiring;

/// <summary>
/// Contrato que cruza el proceso. No es el hecho de dominio: si mañana el hecho gana un campo interno,
/// este mensaje no tiene por qué cambiar. Cambiar el significado de <see cref="ApplicationStatusChangedMessage.To"/>
/// obliga a una v2 de la cola igual que quitar un campo obliga a una v2 del HTTP.
/// El cliente de RabbitMQ publica este tipo en el exchange <c>hiring</c> (el tema), con el nombre
/// de la clase como routing key. La cola del worker está atada a esa key (la suscripción).
/// Dos workers con la misma cola se reparten los mensajes (un grupo). Otra cola, misma key,
/// sería otro grupo y los dos ejecutarían el webhook.
/// </summary>
public interface IIntegrationEvent
{
    Guid MessageId { get; }
    string? TraceId { get; }
}

public sealed record ApplicationSubmittedMessage : IIntegrationEvent
{
    public Guid MessageId { get; init; }
    public int ApplicationId { get; init; }
    public int JobPostingId { get; init; }
    public string? TraceId { get; init; }
}

public sealed record ApplicationStatusChangedMessage : IIntegrationEvent
{
    public Guid MessageId { get; init; }
    public int ApplicationId { get; init; }
    public int JobPostingId { get; init; }
    public string From { get; init; } = "";
    public string To { get; init; } = "";
    public string? TraceId { get; init; }
}
