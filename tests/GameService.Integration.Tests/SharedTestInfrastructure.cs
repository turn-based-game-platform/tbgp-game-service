using NUnit.Framework;
using Platform.Shared.Testing;

// The fixtures share one database and one Redis: they run one at a time, whatever a fixture may declare.
[assembly: LevelOfParallelism(1)]

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// One PostgreSQL and one Redis for all integration test fixtures in this namespace, started once per test run:
/// per fixture, Docker resource contention made the parallel startup flaky.
/// </summary>
[SetUpFixture]
public sealed class SharedTestInfrastructure
{
    private static ServiceTestContainers _containers = null!;

    public static string ConnectionString => _containers.ConnectionString;

    public static string RedisConnectionString => _containers.RedisConnectionString!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp() => _containers = await ServiceTestContainers.StartAsync("game_service");

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        if (_containers is not null)
        {
            await _containers.DisposeAsync();
        }
    }
}
