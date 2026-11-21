using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Testing;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// The committed settings hold only the service's behaviour: the database, Redis, the broker, the identity provider and
/// Seq are the deployment's environment, which comes from its environment file.
/// </summary>
[TestFixture]
public sealed class SettingsTests
{
    [Test]
    public void TheCommittedSettings_ShouldHoldOnlyTheServicesBehaviour()
    {
        var settings = Path.Combine(TestContext.CurrentContext.TestDirectory, "appsettings.json");

        SettingsChecks.EnvironmentKeysIn(settings, "Logging", "AllowedHosts", "Messaging", "Auth:Audience", "Serilog:WriteTo:Console")
            .Should().BeEmpty();
    }
}
