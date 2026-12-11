namespace WebApplication1.Messaging;

/// <summary>
/// Fila del outbox propio. No es una tabla de MassTransit: esa librería, desde la versión 9,
/// no arranca sin una licencia. El cliente de RabbitMQ es Apache-2.0 y no pide clave.
/// La fila se inserta en la misma transacción que la postulación. Si el proceso muere antes
/// de hablar con el broker, la fila sigue y el despachador la manda después.
/// </summary>
public sealed class OutboxRow
{
    public long Id { get; set; }

    public Guid MessageId { get; set; }

    public string TypeName { get; set; } = "";

    public string Payload { get; set; } = "";

    public string? TraceId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? SentAt { get; set; }

    public int Attempts { get; set; }

    public string? LastError { get; set; }
}
