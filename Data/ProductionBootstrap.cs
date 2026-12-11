using CampusEvents.Models;
using CampusEvents.Security;
using Microsoft.AspNetCore.Identity;

namespace CampusEvents.Data;

/// <summary>
/// Creates the CEMS roles and the first real Administrator in a hosted (Production) database.
/// It runs only when an operator starts the application with the <c>bootstrap-admin</c> argument and supplies
/// Bootstrap:AdminEmail / Bootstrap:AdminPassword through their own environment. It is idempotent, never
/// prints the password, never uses the Development SeedAccounts values and never runs while serving HTTP.
/// </summary>
public static class ProductionBootstrap
{
    public const string CommandName = "bootstrap-admin";
    private const string AdministratorDisplayName = "CEMS Administrator";

    public static async Task<int> RunAsync(IServiceProvider services, IConfiguration configuration)
    {
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("ProductionBootstrap");
        var email = configuration["Bootstrap:AdminEmail"];
        var password = configuration["Bootstrap:AdminPassword"];

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogError("Bootstrap:AdminEmail and Bootstrap:AdminPassword must be set in the operator environment.");
            return 2;
        }

        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();

        foreach (var role in new[] { RoleNames.Administrator, RoleNames.Organizer })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var created = await roleManager.CreateAsync(new IdentityRole(role));
                if (!created.Succeeded)
                {
                    return Fail(logger, $"creating role {role}", created);
                }
            }
        }

        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser { UserName = email, Email = email, DisplayName = AdministratorDisplayName };
            var created = await userManager.CreateAsync(user, password);
            if (!created.Succeeded)
            {
                return Fail(logger, "creating the Administrator account", created);
            }
        }

        if (!await userManager.IsInRoleAsync(user, RoleNames.Administrator))
        {
            var added = await userManager.AddToRoleAsync(user, RoleNames.Administrator);
            if (!added.Succeeded)
            {
                return Fail(logger, "assigning the Administrator role", added);
            }
        }

        logger.LogInformation("Production bootstrap complete: roles present; Administrator account {UserId} ready.", user.Id);
        return 0;
    }

    private static int Fail(ILogger logger, string operation, IdentityResult result)
    {
        logger.LogError("Production bootstrap failed while {Operation}: {Errors}", operation,
            string.Join("; ", result.Errors.Select(error => error.Code)));
        return 1;
    }
}
