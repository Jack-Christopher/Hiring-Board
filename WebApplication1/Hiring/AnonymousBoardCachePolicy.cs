using Microsoft.AspNetCore.OutputCaching;

namespace WebApplication1.Hiring;

/// <summary>
/// Output cache solo si no hay usuario. La respuesta de una página con el nombre de alguien,
/// guardada y servida al siguiente visitante, es la sesión de uno mostrada a otro.
/// El tablero público no imprime el nombre. Si la persona ya entró, esta política no guarda.
/// No reemplaza a Redis: esto cachea el HTML de un GET anónimo y corto. Redis cachea el dato
/// que también usa la API. sessionStorage cachea lo que esta pestaña ya vio, y no es la verdad.
/// </summary>
public sealed class AnonymousBoardCachePolicy : IOutputCachePolicy
{
    public ValueTask CacheRequestAsync(OutputCacheContext context, CancellationToken cancellationToken)
    {
        var authenticated = context.HttpContext.User.Identity?.IsAuthenticated == true;
        context.EnableOutputCaching = !authenticated;
        context.AllowCacheLookup = !authenticated;
        context.AllowCacheStorage = !authenticated;
        context.ResponseExpirationTimeSpan = TimeSpan.FromSeconds(30);
        context.CacheVaryByRules.QueryKeys = new[] { "q", "page" };
        return ValueTask.CompletedTask;
    }

    public ValueTask ServeFromCacheAsync(OutputCacheContext context, CancellationToken cancellationToken) =>
        ValueTask.CompletedTask;

    public ValueTask ServeResponseAsync(OutputCacheContext context, CancellationToken cancellationToken) =>
        ValueTask.CompletedTask;
}
