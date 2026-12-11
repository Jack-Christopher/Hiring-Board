using Microsoft.AspNetCore.Identity;

namespace WebApplication1.Identity;

/// <summary>
/// El usuario de Identity. Hereda correo, hash de contraseña y bloqueo.
/// Aunque hoy no agrega columnas, el <c>DbContext</c> y los managers quedan
/// atados a este tipo: una propiedad nueva no obliga a cambiar esas firmas.
/// </summary>
public class AppUser : IdentityUser
{
}
