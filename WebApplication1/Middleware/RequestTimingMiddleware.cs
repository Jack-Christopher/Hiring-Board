using System.Diagnostics;

namespace WebApplication1.Middleware;

/// <summary>
/// Cruza todas las peticiones que llegan hasta aquí y llama al siguiente tramo con <c>next</c>.
/// En <c>Program.cs</c> está después de la autorización: el tiempo que anota es el del endpoint,
/// no el de los middleware que ya se ejecutaron antes (HTTPS, archivos estáticos, routing).
/// </summary>
public class RequestTimingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestTimingMiddleware> _logger;

    public RequestTimingMiddleware(RequestDelegate next, ILogger<RequestTimingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            await _next(context);
        }
        finally
        {
            watch.Stop();
            _logger.LogInformation(
                "HTTP {Method} {Path} respondió {StatusCode} en {ElapsedMs} ms",
                context.Request.Method,
                context.Request.Path,
                context.Response.StatusCode,
                watch.ElapsedMilliseconds);
        }
    }
}
