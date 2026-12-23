using MeetingAgent.Application.Common.Options;
using MeetingAgent.Domain.Identity;
using MeetingAgent.Infrastructure.Identity;
using MeetingAgent.Infrastructure.Persistence;
using MeetingAgent.Tests.Common;
using MeetingAgent.Tests.Persistence.Fakes;
using MeetingAgent.Tests.Users.Fakes;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MeetingAgent.Tests.Persistence;

public sealed class DatabaseSeederTests : IDisposable
{
    private const string AdminEmail = "responsavel@empresa.com.br";
    private const string ConfiguredPassword = "Config#Segura9";

    private readonly UserAdminOptions _options = new() { InitialAdminEmail = AdminEmail };
    private readonly CapturingLoggerProvider _logs = new();
    private readonly IdentityTestHost _host;

    public DatabaseSeederTests()
    {
        _host = CreateHost();
    }

    public void Dispose() => _host.Dispose();

    [Fact(DisplayName = "PG-19 SeedAsync cria o administrador com o e-mail e a senha configurados")]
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

    [Fact(DisplayName = "PG-24 SeedAsync grava somente o hash da senha")]
    public async Task SeedAsync_WhenInitialPasswordConfigured_ShouldStoreOnlyHash()
    {
        _options.InitialAdminPassword = ConfiguredPassword;

        await DatabaseSeeder.SeedAsync(_host.Provider);

        using var scope = _host.Provider.CreateScope();
        var admin = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(AdminEmail))!;
        Assert.DoesNotContain(ConfiguredPassword, admin.PasswordHash!);
    }

    [Theory(DisplayName = "PG-21 SeedAsync sem senha configurada não cria o administrador e avisa")]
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

    [Fact(DisplayName = "PG-34 SeedAsync executado duas vezes mantém um único administrador")]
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

    [Fact(DisplayName = "PG-20 SeedAsync não altera a conta já existente")]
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

    [Fact(DisplayName = "PG-23 SeedAsync falha sem expor a senha recusada pela política")]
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

    [Theory(DisplayName = "PG-21 SeedAsync sem e-mail configurado não cria o administrador e avisa")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SeedAsync_WhenInitialEmailIsMissing_ShouldNotCreateAdministratorAndShouldWarn(string? email)
    {
        _options.InitialAdminEmail = email;
        _options.InitialAdminPassword = ConfiguredPassword;

        await DatabaseSeeder.SeedAsync(_host.Provider);

        using var scope = _host.Provider.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().Users.ToListAsync());
        var warning = Assert.Single(_logs.Entries, entry => entry.Level == LogLevel.Warning);
        Assert.Contains("UserAdmin:InitialAdminEmail", warning.Message);
        Assert.DoesNotContain("UserAdmin:InitialAdminPassword", warning.Message);
        Assert.DoesNotContain(ConfiguredPassword, warning.Message);
    }

    [Fact(DisplayName = "PG-21 SeedAsync sem e-mail e sem senha emite um único aviso com as duas opções")]
    public async Task SeedAsync_WhenInitialEmailAndPasswordAreMissing_ShouldWarnOnceCitingBoth()
    {
        _options.InitialAdminEmail = null;

        await DatabaseSeeder.SeedAsync(_host.Provider);

        var warning = Assert.Single(_logs.Entries, entry => entry.Level == LogLevel.Warning);
        Assert.Contains("UserAdmin:InitialAdminEmail", warning.Message);
        Assert.Contains("UserAdmin:InitialAdminPassword", warning.Message);
    }

    [Fact(DisplayName = "PG-34 SeedAsync executado duas vezes mantém um registro por papel")]
    public async Task SeedAsync_WhenRunTwice_ShouldKeepSingleRecordPerRole()
    {
        await DatabaseSeeder.SeedAsync(_host.Provider);
        await DatabaseSeeder.SeedAsync(_host.Provider);

        using var scope = _host.Provider.CreateScope();
        var roles = await scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>().Roles.Select(role => role.Name!).ToListAsync();
        Assert.Equal(Roles.All.Order(), roles.Order());
    }

    [Fact(DisplayName = "PG-23 SeedAsync desfaz a conta e falha sem expor a senha quando o papel não é atribuído")]
    public async Task SeedAsync_WhenRoleAssignmentFails_ShouldThrowAndNotKeepAccount()
    {
        _options.InitialAdminPassword = ConfiguredPassword;
        using var host = CreateHost(services =>
            services.AddScoped<IUserValidator<ApplicationUser>, FakePersistedUserRejectingValidator>());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => DatabaseSeeder.SeedAsync(host.Provider));

        Assert.DoesNotContain(ConfiguredPassword, exception.ToString());
        using var scope = host.Provider.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().Users.ToListAsync());
    }

    [Fact(DisplayName = "PG-19 SeedAsync cria um único administrador com papel após falha transitória do banco")]
    public async Task SeedAsync_WhenDatabaseFailsTransiently_ShouldRetryAndCreateAdministratorWithRole()
    {
        _options.InitialAdminPassword = ConfiguredPassword;
        var failure = new FakeTransientFailureInterceptor("INSERT INTO \"AspNetUserRoles\"");
        using var host = CreateHost(services => services.ConfigureDbContext<AppDbContext>(options => options
            .ReplaceService<IExecutionStrategyFactory, FakeRetryingExecutionStrategyFactory>()
            .AddInterceptors(failure)));

        await DatabaseSeeder.SeedAsync(host.Provider);

        Assert.True(failure.HasFailed);
        using var scope = host.Provider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = Assert.Single(await userManager.Users.ToListAsync());
        Assert.True(await userManager.IsInRoleAsync(admin, Roles.Administrator));
    }

    private IdentityTestHost CreateHost(Action<IServiceCollection>? configure = null)
        => new(
            services =>
            {
                services.AddSingleton<IOptions<UserAdminOptions>>(Options.Create(_options));
                services.AddLogging(builder => builder.AddProvider(_logs));
                configure?.Invoke(services);
            },
            seedRoles: false);

    private async Task<string?> GetAdminPasswordHashAsync()
    {
        using var scope = _host.Provider.CreateScope();
        var admin = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(AdminEmail);
        return admin?.PasswordHash;
    }
}
