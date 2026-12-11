using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using WebApplication1.Identity;

namespace WebApplication1.Hubs;

/// <summary>
/// El hub no escribe la postulación. Unirse a un grupo solo elige qué pantallas reciben el aviso.
/// El cambio sigue siendo el POST, que lleva el token antifalsificación. Si el socket pudiera mover
/// la tarjeta, habría un segundo camino de escritura sin esa puerta.
/// El atributo de rol es la puerta del enchufe. No reemplaza la política de la fila: acá no hay una fila,
/// hay un canal. El tablero anónimo no lo abre. SignalR sobra cuando nadie más está mirando la misma búsqueda
/// y un refresco manual alcanza; sobra siempre en la página pública, que no tiene sesión que proteger.
/// </summary>
[Authorize(Roles = $"{AppRoles.Admin},{AppRoles.Recruiter}")]
public sealed class PipelineHub : Hub
{
    public Task Watch(int jobPostingId) =>
        Groups.AddToGroupAsync(Context.ConnectionId, $"job-{jobPostingId}");
}
