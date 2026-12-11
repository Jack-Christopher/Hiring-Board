namespace WebApplication1.Models;

/// <summary>
/// Modelo de la vista que muestra <c>UseExceptionHandler("/Home/Error")</c>
/// cuando el entorno no es Development. El id de la traza permite buscar
/// la misma petición en el log sin enseñar la excepción al visitante.
/// </summary>
public class ErrorViewModel
{
    public string? RequestId { get; set; }

    public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
}
