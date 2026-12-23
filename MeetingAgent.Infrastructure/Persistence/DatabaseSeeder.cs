using MeetingAgent.Application.Common.Options;
using MeetingAgent.Domain.Identity;
using MeetingAgent.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MeetingAgent.Infrastructure.Persistence;

public static class DatabaseSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;

        var roleManager = provider.GetRequiredService<RoleManager<IdentityRole>>();
        await EnsureRolesAsync(roleManager);

        var dbContext = provider.GetRequiredService<AppDbContext>();
        var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
        var options = provider.GetRequiredService<IOptions<UserAdminOptions>>().Value;
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DatabaseSeeder).FullName!);

        await EnsureInitialAdministratorAsync(dbContext, userManager, options, logger);
    }

    private static async Task EnsureInitialAdministratorAsync(
        AppDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        UserAdminOptions options,
        ILogger logger)
    {
        var email = options.InitialAdminEmail;
        var password = options.InitialAdminPassword;

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            var missingOptions = new List<string>();
            if (string.IsNullOrWhiteSpace(email))
                missingOptions.Add($"{UserAdminOptions.SectionName}:{nameof(UserAdminOptions.InitialAdminEmail)}");
            if (string.IsNullOrWhiteSpace(password))
                missingOptions.Add($"{UserAdminOptions.SectionName}:{nameof(UserAdminOptions.InitialAdminPassword)}");

            logger.LogWarning(
                "Administrador inicial não criado: defina {Options} para habilitá-lo.",
                string.Join(", ", missingOptions));
            return;
        }

        await dbContext.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            dbContext.ChangeTracker.Clear();

            await using var transaction = await dbContext.Database.BeginTransactionAsync();
            await EnsureUserAsync(userManager, email, "Administrador do Sistema", password, Roles.Administrator);
            await transaction.CommitAsync();
        });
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

        EnsureSucceeded(await userManager.CreateAsync(user, password), $"Falha ao criar o usuário {email}");
        EnsureSucceeded(await userManager.AddToRoleAsync(user, role), $"Falha ao atribuir o papel {role} ao usuário {email}");
    }

    private static void EnsureSucceeded(IdentityResult result, string failureMessage)
    {
        if (result.Succeeded)
            return;

        var errors = string.Join(", ", result.Errors.Select(error => error.Description));
        throw new InvalidOperationException($"{failureMessage}: {errors}");
    }
}
