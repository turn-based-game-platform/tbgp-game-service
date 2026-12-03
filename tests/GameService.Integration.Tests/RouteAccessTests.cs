using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Security;
using Platform.Shared.Testing;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// Who may call each route, read from the routes themselves: anyone only the process's probes (and its API document where
/// it is published), an admin route only an admin — so a new route cannot open, or an admin route lose its policy, without
/// this test failing.
/// </summary>
[TestFixture]
public sealed class RouteAccessTests : GameWebAppTestBase
{
    [Test]
    public void TheRoutesAnyoneMayCall_ShouldBeTheProbesAndTheApiDocument()
    {
        var open = RouteAccess.Of(Factory.Services).Where(route => route.Anonymous).Select(route => route.Route);

        // The test host publishes the API document, as a deployment that turns it on does.
        open.Should().BeEquivalentTo(
            "GET /health", "GET /ready", "GET /version", "GET /openapi/{documentName}.json",
            "GET /scalar/{documentName?}", "GET /scalar/scalar.js", "GET /scalar/scalar.aspnetcore.js", "GET /scalar/favicon.svg");
    }

    [Test]
    public void EveryAdminRoute_ShouldRequireTheAdminPolicy()
    {
        var admin = RouteAccess.Of(Factory.Services).Where(route => route.Route.Contains(" /admin/", StringComparison.Ordinal)).ToList();

        admin.Should().NotBeEmpty();
        admin.Where(route => route.Anonymous || !route.Policies.Contains(PlatformPolicies.Admin))
            .Select(route => route.Route)
            .ShouldBeNone();
    }
}
