using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using WebApplication1.Messaging;

namespace WebApplication1.Health;

/// <summary>
/// <c>/health/live</c> no ejecuta estas pruebas: solo dice que el proceso responde.
/// Reiniciar el sitio porque Redis tardó mata peticiones que igual podían ir a SQL.
/// <c>/health/ready</c> sí las corre. Si la base no está, no hay que mandarle tráfico.
/// Live y ready no son el mismo chequeo. Un orquestador que reinicia por ready confunde
/// "no me mandes gente" con "matame".
/// </summary>
public sealed class RedisHealthCheck : IHealthCheck
{
    private readonly IConfiguration _configuration;
    private readonly IDistributedCache _cache;

    public RedisHealthCheck(IConfiguration configuration, IDistributedCache cache)
    {
        _configuration = configuration;
        _cache = cache;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_configuration.GetConnectionString("Redis")))
            return HealthCheckResult.Healthy("Redis no está configurado.");

        try
        {
            await _cache.GetStringAsync("health:ping", cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy("Redis no responde.", exception);
        }
    }
}

public sealed class RabbitHealthCheck : IHealthCheck
{
    private readonly IConfiguration _configuration;

    public RabbitHealthCheck(IConfiguration configuration) => _configuration = configuration;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_configuration["RabbitMQ:Host"]))
            return HealthCheckResult.Healthy("RabbitMQ no está configurado.");

        try
        {
            // Una conexión corta. No alcanza con mirar que el proceso haya arrancado:
            // el broker puede estar caído y el sitio igual atiende lecturas.
            await using var connection = await RabbitTopology.CreateFactory(_configuration).CreateConnectionAsync(cancellationToken);
            return connection.IsOpen
                ? HealthCheckResult.Healthy()
                : HealthCheckResult.Unhealthy("RabbitMQ no aceptó la conexión.");
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy("RabbitMQ no responde.", exception);
        }
    }
}
