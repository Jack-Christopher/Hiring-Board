using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using WebApplication1.Hiring;

namespace WebApplication1.Middleware;

/// <summary>
/// La API habla ProblemDetails. La pantalla, si la excepción se escapa, cae en la página de error,
/// que no imprime el stack. Un 400 es el formato (lo arma el filtro de <c>[ApiController]</c> antes de llegar acá).
/// Un 409 es regla o concurrencia. Un 404 es "no está", también cuando la fila es de otro y no queremos confirmarla.
/// Un 401 es la puerta. Un 500 no cuenta el mensaje de SQL: ese texto trae nombres de tabla y a veces datos.
/// El id de la petición va en la respuesta para poder buscar la línea en el log, no la excepción.
/// </summary>
public sealed class ApiProblemMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ApiProblemMiddleware> _logger;

    public ApiProblemMiddleware(RequestDelegate next, ILogger<ApiProblemMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception exception) when (context.Request.Path.StartsWithSegments("/api"))
        {
            await WriteAsync(context, exception);
        }
    }

    private async Task WriteAsync(HttpContext context, Exception exception)
    {
        var (status, title, detail) = exception switch
        {
            NotFoundException notFound => (StatusCodes.Status404NotFound, "No encontrado", notFound.Message),
            ConcurrencyConflictException conflict => (StatusCodes.Status409Conflict, "Conflicto", conflict.Message),
            IllegalTransitionException illegal => (StatusCodes.Status409Conflict, "Transición no permitida", illegal.Message),
            DuplicateApplicationException duplicate => (StatusCodes.Status409Conflict, "Conflicto", duplicate.Message),
            DomainRuleException rule => (StatusCodes.Status400BadRequest, "Regla de negocio", rule.Message),
            _ => (StatusCodes.Status500InternalServerError, "Error", "No se pudo completar la petición.")
        };

        if (status == StatusCodes.Status500InternalServerError)
            _logger.LogError(exception, "Fallo no controlado en {Path}", context.Request.Path);
        else
            _logger.LogInformation("Petición rechazada {Status} en {Path}", status, context.Request.Path);

        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail
        };
        problem.Extensions["traceId"] = context.TraceIdentifier;
        await context.Response.WriteAsJsonAsync(problem);
    }
}

/// <summary>
/// La pantalla no debe mostrar un JSON. Un 409 vuelve a la página anterior con un mensaje corto.
/// El referer solo se usa si es de este host: si no, un enlace externo recibiría al usuario recién autenticado.
/// </summary>
public sealed class HiringExceptionFilter : IExceptionFilter
{
    private readonly ITempDataDictionaryFactory _tempData;

    public HiringExceptionFilter(ITempDataDictionaryFactory tempData) => _tempData = tempData;

    public void OnException(ExceptionContext context)
    {
        if (context.HttpContext.Request.Path.StartsWithSegments("/api"))
            return;

        switch (context.Exception)
        {
            case NotFoundException:
                context.Result = new NotFoundResult();
                context.ExceptionHandled = true;
                break;
            case DomainRuleException rule:
                var temp = _tempData.GetTempData(context.HttpContext);
                temp["Flash"] = rule.Message;
                context.Result = new RedirectResult(SameHostReferer(context.HttpContext) ?? "/");
                context.ExceptionHandled = true;
                break;
        }
    }

    private static string? SameHostReferer(HttpContext context)
    {
        var referer = context.Request.Headers.Referer.ToString();
        if (!Uri.TryCreate(referer, UriKind.Absolute, out var uri))
            return null;
        return uri.Host == context.Request.Host.Host ? referer : null;
    }
}
