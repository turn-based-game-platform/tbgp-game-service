using NUnit.Framework;
using Testcontainers.PostgreSql;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// Shared Testcontainers PostgreSQL for all integration test fixtures in this namespace.
/// A single container is started once per test run (instead of one per fixture), which
/// avoids Docker resource contention that caused flaky parallel startup failures.
/// </summary>
[SetUpFixture]
public sealed class SharedTestInfrastructure
{
    private static PostgreSqlContainer _container = null!;

    /// <summary>Connection string shared by all fixtures.</summary>
    public static string ConnectionString { get; private set; } = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("game_service")
            .WithUsername("game_service_user")
            .WithPassword("test")
            .Build();

        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }
}