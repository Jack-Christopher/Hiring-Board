using System.ComponentModel.DataAnnotations;

namespace WebApplication1.ViewModels;

/// <summary>
/// Lo que envía el formulario de entrada. No es el usuario de Identity:
/// de aquí solo salen correo y contraseña hacia <c>SignInManager</c>.
/// </summary>
public class LoginViewModel
{
    [Required(ErrorMessage = "El correo es obligatorio.")]
    [EmailAddress(ErrorMessage = "El correo no es válido.")]
    [Display(Name = "Correo")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "La contraseña es obligatoria.")]
    [DataType(DataType.Password)]
    [Display(Name = "Contraseña")]
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// A dónde volver después de entrar. El controller solo redirige si es una ruta de este sitio.
    /// </summary>
    public string? ReturnUrl { get; set; }
}
