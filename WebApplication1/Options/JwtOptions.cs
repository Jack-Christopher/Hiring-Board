namespace WebApplication1.Options;

/// <summary>
/// Firma y vigencia del JWT. La clave no va en <c>appsettings.json</c>:
/// en Development está en el archivo de desarrollo, y en un despliegue real
/// la pisa la variable <c>Jwt__Key</c>.
/// </summary>
public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "WebApplication1";

    public string Audience { get; set; } = "WebApplication1";

    public string Key { get; set; } = string.Empty;

    public int ExpiresMinutes { get; set; } = 60;
}
