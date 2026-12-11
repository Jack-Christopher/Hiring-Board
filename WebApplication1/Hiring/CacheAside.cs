using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;

namespace WebApplication1.Hiring;

/// <summary>
/// Número que viaja dentro de la clave. <see cref="IDistributedCache"/> no sabe borrar por prefijo:
/// no existe "borra todo lo que empiece por jobs:". Al publicar se incrementa el número y las claves
/// viejas dejan de pedirse. El TTL corto es el respaldo si el incremento falla porque Redis no está.
/// Sin ese respaldo, un fallo de Redis al invalidar dejaría el listado viejo hasta reiniciar el proceso.
/// </summary>
public sealed class CacheVersion
{
    private readonly IDistributedCache _cache;
    private readonly ILogger<CacheVersion> _logger;

    public CacheVersion(IDistributedCache cache, ILogger<CacheVersion> logger)
    {
        _cache = cache;
        _logger = logger;
    }

    public async Task<long> CurrentAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            var raw = await _cache.GetStringAsync(Key(name), cancellationToken);
            return long.TryParse(raw, out var value) ? value : 0;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "No se pudo leer la versión de caché {CacheName}", name);
            return 0;
        }
    }

    public async Task BumpAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            var next = await CurrentAsync(name, cancellationToken) + 1;
            await _cache.SetStringAsync(Key(name), next.ToString(), cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "No se pudo invalidar la caché {CacheName}", name);
        }
    }

    public static string Jobs => "jobs";

    public static string Rank(int jobPostingId) => $"rank:{jobPostingId}";

    private static string Key(string name) => $"version:{name}";
}

/// <summary>
/// Cache-aside. Lee la clave; si no está, calcula y guarda. El cerrojo es la estampida:
/// sin él, un reinicio manda N peticiones iguales a SQL porque todas ven la clave vacía a la vez.
/// El cerrojo es de este proceso. Dos servidores todavía pueden coincidir. Un lock distribuido mal
/// hecho se convierte en una caída; un pico de lecturas iguales, SQL lo aguanta. Por eso no hay más.
/// Si Redis no contesta en medio segundo, se calcula contra SQL y no se guarda. El listado no depende
/// de que la caché esté viva. Eso es el degradado: peor latencia, misma respuesta.
/// </summary>
public sealed class CacheAside
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new();
    private readonly IDistributedCache _cache;
    private readonly ILogger<CacheAside> _logger;

    public CacheAside(IDistributedCache cache, ILogger<CacheAside> logger)
    {
        _cache = cache;
        _logger = logger;
    }

    public async Task<T> GetOrCreateAsync<T>(string key, Func<CancellationToken, Task<T>> factory, CancellationToken cancellationToken)
    {
        var cached = await TryGetAsync<T>(key, cancellationToken);
        if (cached is not null)
            return cached;

        var gate = Gates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            cached = await TryGetAsync<T>(key, cancellationToken);
            if (cached is not null)
                return cached;

            var created = await factory(cancellationToken);
            await TrySetAsync(key, created, cancellationToken);
            return created;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<T?> TryGetAsync<T>(string key, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMilliseconds(500));
            var json = await _cache.GetStringAsync(key, timeout.Token);
            return json is null ? default : JsonSerializer.Deserialize<T>(json);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception, "Caché no disponible para {CacheKey}. Sigue la consulta.", key);
            return default;
        }
    }

    private async Task TrySetAsync<T>(string key, T value, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMilliseconds(500));
            await _cache.SetStringAsync(
                key,
                JsonSerializer.Serialize(value),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60) },
                timeout.Token);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(exception, "No se pudo guardar la caché {CacheKey}", key);
        }
    }
}
