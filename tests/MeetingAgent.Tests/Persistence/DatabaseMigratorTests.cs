using MeetingAgent.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace MeetingAgent.Tests.Persistence;

public sealed class DatabaseMigratorTests
{
    [Fact(DisplayName = "PG-17 MigrateAsync cria o schema em banco vazio, sem executar o seed")]
    public async Task MigrateAsync_WhenDatabaseIsEmpty_ShouldCreateTablesWithoutSeeding()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        await using var provider = BuildProvider(options => options.UseSqlite(connection));

        await DatabaseMigrator.MigrateAsync(provider);

        using var scope = provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tables = await context.Database
            .SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE '\\_\\_%' ESCAPE '\\'")
            .ToListAsync();
        Assert.Equal(
            [
                "AspNetRoleClaims", "AspNetRoles", "AspNetUserClaims", "AspNetUserLogins", "AspNetUserRoles", "AspNetUserTokens",
                "AspNetUsers", "AuditLogs", "Clients", "Conversations", "Meetings", "Messages", "Notifications"
            ],
            tables.Order(StringComparer.Ordinal));
        Assert.Empty(await context.Roles.ToListAsync());
    }

    [Fact(DisplayName = "PG-18 MigrateAsync propaga a falha de conexão com o banco")]
    public async Task MigrateAsync_WhenDatabaseIsUnreachable_ShouldPropagateException()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "banco.db");
        await using var provider = BuildProvider(options => options.UseSqlite($"DataSource={databasePath}"));

        await Assert.ThrowsAsync<SqliteException>(() => DatabaseMigrator.MigrateAsync(provider));
    }

    private static ServiceProvider BuildProvider(Action<DbContextOptionsBuilder> useDatabase)
        => new ServiceCollection()
            .AddDbContext<AppDbContext>(options =>
            {
                useDatabase(options);
                // O snapshot é do Npgsql: em SQLite o EF sempre acusa diferença de modelo e interrompe a migração.
                options.ConfigureWarnings(warnings => warnings.Ignore(RelationalEventId.PendingModelChangesWarning));
            })
            .BuildServiceProvider();
}
