using MeetingAgent.Application.Common.Options;
using MeetingAgent.Domain.Identity;
using MeetingAgent.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MeetingAgent.Infrastructure.Persistence;

public static class DatabaseSeeder
{
    private const string InitialAdminEmail = "admin@meetingagent.local";

    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;

        var roleManager = provider.GetRequiredService<RoleManager<IdentityRole>>();
        await EnsureRolesAsync(roleManager);

        var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
        var options = provider.GetRequiredService<IOptions<UserAdminOptions>>().Value;
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DatabaseSeeder).FullName!);

        await EnsureInitialAdministratorAsync(userManager, options, logger);
    }

    private static async Task EnsureInitialAdministratorAsync(
        UserManager<ApplicationUser> userManager,
        UserAdminOptions options,
        ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(options.InitialAdminPassword))
        {
            logger.LogWarning(
                "Administrador inicial {Email} não criado: defina {Option} para habilitá-lo.",
                InitialAdminEmail,
                $"{UserAdminOptions.SectionName}:{nameof(UserAdminOptions.InitialAdminPassword)}");
            return;
        }

        await EnsureUserAsync(userManager, InitialAdminEmail, "Administrador do Sistema", options.InitialAdminPassword, Roles.Administrator);
    }

    private static async Task EnsureRolesAsync(RoleManager<IdentityRole> roleManager)
    {
        foreach (var role in Roles.All)
        {
            if (await roleManager.RoleExistsAsync(role))
                continue;

            await roleManager.CreateAsync(new IdentityRole(role));
        }
    }

    private static async Task EnsureUserAsync(
        UserManager<ApplicationUser> userManager,
        string email,
        string fullName,
        string password,
        string role)
    {
        var existing = await userManager.FindByEmailAsync(email);
        if (existing is not null)
            return;

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName
        };

        var result = await userManager.CreateAsync(user, password);
        if (!result.Succeeded)
        {
            var errors = string.Join(", ", result.Errors.Select(error => error.Description));
            throw new InvalidOperationException($"Falha ao criar o usuário {email}: {errors}");
        }

        await userManager.AddToRoleAsync(user, role);
    }
}
