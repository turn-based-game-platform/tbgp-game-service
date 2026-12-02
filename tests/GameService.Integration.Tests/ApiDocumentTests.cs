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

    private JsonElement _document;

    [OneTimeSetUp]
    public async Task ReadTheDocument()
    {
        using var client = Anonymous();
        _document = await ApiDocumentChecks.ReadAsync(client);
    }

    [Test]
    public void TheDocument_ShouldNameEveryAnswer()
    {
        ApiDocumentChecks.ProblemsOf(_document).ShouldBeNone();
    }

    [Test]
    public void EveryRoute_ShouldDeclareTheRefusalsOfItsDomain() =>
        ApiDocumentChecks.MissingAnswers(_document, DomainRefusals).ShouldBeNone();

    [Test]
    public void ARollbacksTargetStep_ShouldCarryTheEarliestStepInTheDocument()
    {
        var step = _document.GetProperty("components").GetProperty("schemas").GetProperty("RollbackRequest")
            .GetProperty("properties").GetProperty("targetStepNumber");

        step.TryGetProperty("minimum", out var minimum).Should().BeTrue(step.GetRawText());
        minimum.GetDecimal().Should().Be(GameSession.StartStepNumber);
    }
}
