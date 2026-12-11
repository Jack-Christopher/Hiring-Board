namespace WebApplication1.Options;

/// <summary>
/// Tope de página, tamaño del CV, carpeta y el intervalo del reloj. No hay contraseñas aquí.
/// El orden real de configuración, de mayor a menor prioridad, es: argumentos de la línea
/// de comandos, variables de entorno (<c>Hiring__MaxCvBytes</c>), <c>appsettings.Development.json</c>
/// y al final <c>appsettings.json</c>. Lo que está en el JSON base no es un secreto: lo pisa el entorno.
/// Las claves de Redis, RabbitMQ y JWT no viven en <c>appsettings.json</c> por eso.
/// Frase de entrevista: "el último proveedor que se agrega gana, y el entorno se agrega después del JSON".
/// </summary>
public class HiringOptions
{
    public const string SectionName = "Hiring";

    public int PageSize { get; set; } = 20;

    public int MaxPageSize { get; set; } = 50;

    public int StaleDays { get; set; } = 7;

    public long MaxCvBytes { get; set; } = 2 * 1024 * 1024;

    public string CvRoot { get; set; } = "";

    public string? HiredWebhookUrl { get; set; }

    public int CloseJobEverySeconds { get; set; } = 60;
}

/// <summary>
/// Orígenes permitidos para un cliente que no es este sitio. La lista vacía no abre la API al mundo.
/// </summary>
public class ClientCorsOptions
{
    public const string SectionName = "Cors";

    public string[] Origins { get; set; } = [];
}
