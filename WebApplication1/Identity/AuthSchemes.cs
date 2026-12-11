namespace WebApplication1.Identity;

/// <summary>
/// Nombre del esquema que elige la credencial.
/// La pantalla no manda <c>Authorization</c>, así que cae en la cookie.
/// <c>/api</c> exige el JWT: si la cookie sirviera también ahí, otro sitio podría
/// disparar POST con la sesión del navegador.
/// </summary>
public static class AuthSchemes
{
    public const string Smart = "Smart";
}
