using MeetingAgent.Application.Common.Options;
using MeetingAgent.Domain.Identity;
using MeetingAgent.Infrastructure.Identity;
using MeetingAgent.Infrastructure.Persistence;
using MeetingAgent.Tests.Common;
using MeetingAgent.Tests.Users.Fakes;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MeetingAgent.Tests.Persistence;

public sealed class DatabaseSeederTests : IDisposable
{
    private const string AdminEmail = "admin@meetingagent.local";
    private const string ConfiguredPassword = "Config#Segura9";

    private readonly UserAdminOptions _options = new();
    private readonly CapturingLoggerProvider _logs = new();
    private readonly IdentityTestHost _host;

    public DatabaseSeederTests()
    {
        _host = new IdentityTestHost(
            services =>
            {
                services.AddSingleton<IOptions<UserAdminOptions>>(Options.Create(_options));
                services.AddLogging(builder => builder.AddProvider(_logs));
            },
            seedRoles: false);
    }

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task SeedAsync_WhenInitialPasswordConfigured_ShouldCreateAdministratorWithThatPassword()
    {
        _options.InitialAdminPassword = ConfiguredPassword;

        await DatabaseSeeder.SeedAsync(_host.Provider);

        using var scope = _host.Provider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await userManager.FindByEmailAsync(AdminEmail);
        Assert.NotNull(admin);
        Assert.True(admin!.IsActive);
        Assert.True(await userManager.IsInRoleAsync(admin, Roles.Administrator));
        Assert.True(await userManager.CheckPasswordAsync(admin, ConfiguredPassword));
    }

    [Fact]
    public async Task SeedAsync_WhenInitialPasswordConfigured_ShouldStoreOnlyHash()
    {
        _options.InitialAdminPassword = ConfiguredPassword;

        await DatabaseSeeder.SeedAsync(_host.Provider);

        using var scope = _host.Provider.CreateScope();
        var admin = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(AdminEmail))!;
        Assert.DoesNotContain(ConfiguredPassword, admin.PasswordHash!);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SeedAsync_WhenInitialPasswordIsMissing_ShouldNotCreateAdministratorAndShouldWarn(string? password)
    {
        _options.InitialAdminPassword = password;

        await DatabaseSeeder.SeedAsync(_host.Provider);

        using var scope = _host.Provider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Null(await userManager.FindByEmailAsync(AdminEmail));
        var warning = Assert.Single(_logs.Entries, entry => entry.Level == LogLevel.Warning);
        Assert.Contains("UserAdmin:InitialAdminPassword", warning.Message);
    }

    [Fact]
    public async Task SeedAsync_WhenInitialPasswordIsMissing_ShouldStillCreateRoles()
    {
        await DatabaseSeeder.SeedAsync(_host.Provider);

        using var scope = _host.Provider.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles.All)
            Assert.True(await roleManager.RoleExistsAsync(role));
    }

    [Fact]
    public async Task SeedAsync_WhenRunTwice_ShouldKeepSingleAdministratorUnchanged()
    {
        _options.InitialAdminPassword = ConfiguredPassword;
        await DatabaseSeeder.SeedAsync(_host.Provider);
        var hashAfterFirstRun = await GetAdminPasswordHashAsync();

        await DatabaseSeeder.SeedAsync(_host.Provider);

        Assert.Equal(hashAfterFirstRun, await GetAdminPasswordHashAsync());
        using var scope = _host.Provider.CreateScope();
        var admins = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().GetUsersInRoleAsync(Roles.Administrator);
        Assert.Single(admins);
    }

    [Fact]
    public async Task SeedAsync_WhenAdministratorAlreadyExists_ShouldNotChangePasswordOrData()
    {
        await DatabaseSeeder.SeedAsync(_host.Provider);
        await _host.AddUserAsync(AdminEmail, Roles.Administrator, password: "Original#Senha1", fullName: "Admin Existente");
        _options.InitialAdminPassword = ConfiguredPassword;

        await DatabaseSeeder.SeedAsync(_host.Provider);

        using var scope = _host.Provider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = (await userManager.FindByEmailAsync(AdminEmail))!;
        Assert.Equal("Admin Existente", admin.FullName);
        Assert.True(await userManager.CheckPasswordAsync(admin, "Original#Senha1"));
        Assert.False(await userManager.CheckPasswordAsync(admin, ConfiguredPassword));
    }

    [Fact]
    public async Task SeedAsync_WhenPasswordViolatesPolicy_ShouldThrowWithoutLeakingPassword()
    {
        const string weakPassword = "curta";
        _options.InitialAdminPassword = weakPassword;

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => DatabaseSeeder.SeedAsync(_host.Provider));

        Assert.DoesNotContain(weakPassword, exception.Message);
        Assert.DoesNotContain(_logs.Entries, entry => entry.Message.Contains(weakPassword));
    }

    [Fact]
    public async Task SeedAsync_WhenPasswordConfigured_ShouldNeverWritePasswordToLogs()
    {
        _options.InitialAdminPassword = ConfiguredPassword;

        await DatabaseSeeder.SeedAsync(_host.Provider);

        Assert.DoesNotContain(_logs.Entries, entry => entry.Message.Contains(ConfiguredPassword));
    }

    private async Task<string?> GetAdminPasswordHashAsync()
    {
        using var scope = _host.Provider.CreateScope();
        var admin = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(AdminEmail);
        return admin?.PasswordHash;
    }
}
