using System.ComponentModel.DataAnnotations;

namespace WebApplication1.Dtos;

/// <summary>
/// Cuerpo de <c>POST /api/account/token</c>. Mismas credenciales que el formulario,
/// otro contrato: la respuesta no es una cookie, es un JWT para el header Authorization.
/// </summary>
public class TokenRequest
{
    [Required(ErrorMessage = "El correo es obligatorio.")]
    [EmailAddress(ErrorMessage = "El correo no es válido.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "La contraseña es obligatoria.")]
    public string Password { get; set; } = string.Empty;
}

/// <summary>
/// Lo que el cliente guarda y reenvía. <c>ExpiresAt</c> es UTC;
/// el servidor igual rechaza el token cuando vence, aunque el cliente no mire esta fecha.
/// </summary>
public class TokenResponse
{
    public string AccessToken { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }
}
