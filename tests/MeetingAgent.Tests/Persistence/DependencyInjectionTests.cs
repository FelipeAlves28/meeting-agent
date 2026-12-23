using MeetingAgent.Infrastructure;
using MeetingAgent.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MeetingAgent.Tests.Persistence;

public sealed class DependencyInjectionTests
{
    private const string ConnectionString = "Host=banco.invalid;Database=meetingagent;Username=app;Password=qualquer";

    [Fact(DisplayName = "PG-02 AddInfrastructure registra AppDbContext com o provider Npgsql")]
    public void AddInfrastructure_WhenConnectionStringConfigured_ShouldUseNpgsqlProvider()
    {
        using var provider = BuildProvider(ConnectionString);
        using var scope = provider.CreateScope();

        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", context.Database.ProviderName);
    }

    [Fact(DisplayName = "PG-02 AddInfrastructure habilita nova tentativa em falhas transitórias")]
    public void AddInfrastructure_WhenConnectionStringConfigured_ShouldRetryTransientFailures()
    {
        using var provider = BuildProvider(ConnectionString);
        using var scope = provider.CreateScope();

        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.True(context.Database.CreateExecutionStrategy().RetriesOnFailure);
    }

    [Theory(DisplayName = "PG-03 AddInfrastructure falha sem connection string")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AddInfrastructure_WhenConnectionStringIsMissing_ShouldThrowCitingOption(string? connectionString)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => BuildProvider(connectionString));

        Assert.Contains("ConnectionStrings:Default", exception.Message);
    }

    private static ServiceProvider BuildProvider(string? connectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = connectionString })
            .Build();

        return new ServiceCollection()
            .AddInfrastructure(configuration)
            .BuildServiceProvider();
    }
}
