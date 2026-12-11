using Microsoft.AspNetCore.Identity;

namespace WebApplication1.Identity;

/// <summary>
/// Crea los roles y, solo si la configuración trae correo y contraseña, un admin.
/// En Development esos datos son de ejemplo. No se llama en producción:
/// un arranque no debería inventar un administrador con una clave conocida.
/// </summary>
public static class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("IdentitySeeder");

        foreach (var role in new[] { AppRoles.Admin, AppRoles.User, AppRoles.Candidate, AppRoles.Recruiter })
        {
            if (!await roles.RoleExistsAsync(role))
            {
                var created = await roles.CreateAsync(new IdentityRole(role));
                if (!created.Succeeded)
                    throw new InvalidOperationException(Describe(created));
            }
        }

        var email = configuration["Admin:Email"];
        var password = configuration["Admin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogInformation("Sin Admin:Email y Admin:Password no se crea el administrador.");
        }
        else
        {
            var admin = await users.FindByEmailAsync(email);
            if (admin is null)
            {
                admin = new AppUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true
                };
                var created = await users.CreateAsync(admin, password);
                if (!created.Succeeded)
                    throw new InvalidOperationException(Describe(created));

                logger.LogInformation("Administrador {Email} creado", email);
            }

            if (!await users.IsInRoleAsync(admin, AppRoles.Admin))
            {
                var assigned = await users.AddToRoleAsync(admin, AppRoles.Admin);
                if (!assigned.Succeeded)
                    throw new InvalidOperationException(Describe(assigned));
            }
        }

        await Hiring.HiringSeeder.SeedAsync(scope.ServiceProvider);
    }

    private static string Describe(IdentityResult result) =>
        string.Join("; ", result.Errors.Select(error => error.Description));
}
