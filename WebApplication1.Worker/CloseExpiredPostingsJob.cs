using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WebApplication1.Data;
using WebApplication1.Hiring;
using WebApplication1.Options;

namespace WebApplication1.Worker;

/// <summary>
/// Job de reloj. No espera un mensaje: la fecha llega aunque nadie publique nada.
/// <c>ExecuteUpdate</c> es un solo UPDATE. Traer las filas para ponerles "cerrada" gasta memoria
/// y abre una carrera con quien edita esa búsqueda. El UPDATE único no carga entidades.
/// El alcance se crea en cada tick. Este servicio es singleton; un DbContext guardado en el
/// constructor quedaría vivo toda la vida del proceso y no es thread-safe.
/// No vive en el mismo loop que la cola. Si se mezclan, un broker caído frena el cierre por fecha,
/// o un cierre lento atrasa los mensajes. Son dos trabajos.
/// </summary>
public sealed class CloseExpiredPostingsJob : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<CloseExpiredPostingsJob> _logger;

    public CloseExpiredPostingsJob(IServiceScopeFactory scopes, ILogger<CloseExpiredPostingsJob> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await CloseAsync(stoppingToken);
        var every = TimeSpan.FromSeconds(60);
        await using (var scope = _scopes.CreateAsyncScope())
        {
            var options = scope.ServiceProvider.GetRequiredService<IOptions<HiringOptions>>().Value;
            if (options.CloseJobEverySeconds > 0)
                every = TimeSpan.FromSeconds(options.CloseJobEverySeconds);
        }

        using var timer = new PeriodicTimer(every);
        while (await timer.WaitForNextTickAsync(stoppingToken))
            await CloseAsync(stoppingToken);
    }

    private async Task CloseAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var now = clock.GetUtcNow().UtcDateTime;
        var closed = await db.JobPostings
            .Where(job => job.Status == JobPostingStatus.Publicada && job.ClosesOn != null && job.ClosesOn < now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(job => job.Status, JobPostingStatus.Cerrada), cancellationToken);

        _logger.LogInformation("Búsquedas cerradas por fecha {Count}", closed);
    }
}
