using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using WebApplication1.Identity;

namespace WebApplication1.Hiring;

public sealed class ViewApplicationRequirement : IAuthorizationRequirement;

public sealed class ViewProfileRequirement : IAuthorizationRequirement;

/// <summary>
/// Autorización por recurso. <c>[Authorize(Roles = Recruiter)]</c> dice qué puede hacer un rol.
/// No dice si esta fila es de quien pide. Un candidato con un id ajeno en la URL no debe recibir 403:
/// el 403 confirma que la fila existe. El controller, si esta política no pasa, responde 404.
/// El handler no abre la base. La fila ya vino cargada, con el candidato. Si el include se olvida,
/// el id queda vacío y el candidato recibe 404: se ve el bug, no se filtra la fila del otro.
/// </summary>
public sealed class ViewApplicationHandler : AuthorizationHandler<ViewApplicationRequirement, Application>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        ViewApplicationRequirement requirement,
        Application resource)
    {
        if (IsStaff(context.User))
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is not null && resource.Candidate?.UserId == userId)
            context.Succeed(requirement);

        return Task.CompletedTask;
    }

    private static bool IsStaff(ClaimsPrincipal user) =>
        user.IsInRole(AppRoles.Admin) || user.IsInRole(AppRoles.Recruiter);
}

public sealed class ViewProfileHandler : AuthorizationHandler<ViewProfileRequirement, CandidateProfile>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        ViewProfileRequirement requirement,
        CandidateProfile resource)
    {
        if (context.User.IsInRole(AppRoles.Admin) || context.User.IsInRole(AppRoles.Recruiter))
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is not null && resource.UserId == userId)
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}
