using System.ComponentModel.DataAnnotations;

namespace WebApplication1.ViewModels;

/// <summary>
/// Alta de una cuenta con rol User. El admin no sale de este formulario:
/// lo crea el seeder, para que registrarse no conceda el rol que ve todas las notas.
/// </summary>
public class RegisterViewModel
{
    [Required(ErrorMessage = "El correo es obligatorio.")]
    [EmailAddress(ErrorMessage = "El correo no es válido.")]
    [Display(Name = "Correo")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "La contraseña es obligatoria.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "La contraseña debe tener al menos 8 caracteres.")]
    [DataType(DataType.Password)]
    [Display(Name = "Contraseña")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Repite la contraseña.")]
    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Las contraseñas no coinciden.")]
    [Display(Name = "Repetir contraseña")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
