using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// The API document a client's types are generated from: every route names the body of its success (or none, as 204
/// says) and each of its refusals as the platform's problem — those of its handler, its domain and its game declared by
/// the route, the platform's own added by the platform — and a request body carries the bounds its validator holds.
/// </summary>
[TestFixture]
public sealed class ApiDocumentTests : GameWebAppTestBase
{
    // The refusals each route's handler, domain or game may answer. A command's 409 is also a concurrent change of the
    // session (its row version), the only 409 of a rollback.
    private static readonly Dictionary<string, int[]> DomainRefusals = new()
    {
        ["GET /sessions/{id}"] = [404],
        ["POST /sessions/{id}/setup"] = [404, 409, 422],
        ["POST /sessions/{id}/turns"] = [404, 409, 422],
        ["GET /admin/sessions/{id}/history"] = [404],
        ["POST /admin/sessions/{id}/force-finish"] = [404, 409, 422],
        ["POST /admin/sessions/{id}/rollback"] = [404, 409, 422],
    };

    [Test]
    public async Task EveryRoute_ShouldNameItsSuccessAndEachRefusalAsThePlatformsProblem()
    {
        using var client = Anonymous();

        ApiDocumentChecks.ProblemsOf(await ApiDocumentChecks.ReadAsync(client)).ShouldBeNone();
    }

    [Test]
    public async Task EveryRoute_ShouldDeclareTheRefusalsOfItsDomain()
    {
        using var client = Anonymous();
        var paths = (await ApiDocumentChecks.ReadAsync(client)).GetProperty("paths");

        DomainRefusals
            .SelectMany(route => route.Value
                .Where(status => !Answers(paths, route.Key).Contains(status.ToString(CultureInfo.InvariantCulture)))
                .Select(status => $"{route.Key}: no {status}"))
            .ShouldBeNone();
    }

    [Test]
    public async Task ARollbacksTargetStep_ShouldCarryTheEarliestStepInTheDocument()
    {
        using var client = Anonymous();
        var schemas = (await ApiDocumentChecks.ReadAsync(client)).GetProperty("components").GetProperty("schemas");

        var step = schemas.GetProperty("RollbackRequest").GetProperty("properties").GetProperty("targetStepNumber");

        step.TryGetProperty("minimum", out var minimum).Should().BeTrue(step.GetRawText());
        minimum.GetDecimal().Should().Be(GameSession.StartStepNumber);
    }

    // The statuses an operation answers, by its method and path as the document names them ("POST /sessions/{id}/turns").
    private static List<string> Answers(JsonElement paths, string route)
    {
        var separator = route.IndexOf(' ', StringComparison.Ordinal);
        var (method, path) = (route[..separator], route[(separator + 1)..]);
        return paths.TryGetProperty(path, out var item)
            ? [.. item.EnumerateObject()
                .Where(operation => operation.Name.Equals(method, StringComparison.OrdinalIgnoreCase))
                .SelectMany(operation => operation.Value.GetProperty("responses").EnumerateObject())
                .Select(answer => answer.Name)]
            : [];
    }
}
