namespace WebApplication1.Middleware;

/// <summary>
/// Cabeceras que el navegador aplica a la respuesta, sea HTML o JSON.
/// Van pronto en el pipeline para que también cubran el 401 y la página de error.
/// No hay Content-Security-Policy: cerrarla bien obliga a inventariar cada script,
/// y aquí el objetivo es ver las cabeceras que no rompen la página.
/// </summary>
public class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;

    public SecurityHeadersMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        return _next(context);
    }
}
