using NUnit.Framework;
using Platform.Shared.Testing;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// Shared Testcontainers (PostgreSQL + Redis) for all integration test fixtures in this
/// namespace. One of each is started once per test run (instead of per fixture), which
/// avoids Docker resource contention that caused flaky parallel startup failures.
/// </summary>
[SetUpFixture]
public sealed class SharedTestInfrastructure
{
    private static PostgreSqlContainer _postgres = null!;
    private static RedisContainer _redis = null!;

    /// <summary>PostgreSQL connection string shared by all fixtures.</summary>
    public static string ConnectionString { get; private set; } = null!;

    /// <summary>Redis connection string shared by all fixtures.</summary>
    public static string RedisConnectionString { get; private set; } = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        // The platform's own images and UTF-8 databases (Platform.Shared.Testing), the versions the local stack runs.
        _postgres = TestPostgres.Builder()
            .WithDatabase("game_service")
            .WithUsername("game_service_user")
            .WithPassword("test")
            .Build();
        _redis = new RedisBuilder(TestImages.Redis).Build();

        await Task.WhenAll(_postgres.StartAsync(), _redis.StartAsync());
        ConnectionString = _postgres.GetConnectionString();
        RedisConnectionString = _redis.GetConnectionString();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        if (_postgres is not null)
        {
            await _postgres.DisposeAsync();
        }

        if (_redis is not null)
        {
            await _redis.DisposeAsync();
        }
    }
}
