using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Testing;
using Platform.Shared.Web;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;
using SessionErrors = TurnBasedGame.GameService.Domain.Errors.DomainErrors.GameSession;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// The API document a client's types are generated from, in the platform's one form: every route named, tagged and
/// described, its success typed and each refusal the platform's problem naming its codes — those of its handler, its
/// domain and its game declared by the route, the platform's own added by the platform — and a request body carries the
/// bounds its validator holds.
/// </summary>
[TestFixture]
public sealed class ApiDocumentTests : GameWebAppTestBase
{
    // The refusals each route's handler, domain or game may answer. A command's 409 is also a concurrent change of the
    // session (its row version), the only 409 of a rollback; of a game's own refusals, one per kind stands for the rest.
    private static readonly Dictionary<string, (int Status, string Code)[]> DomainRefusals = new()
    {
        ["GET /sessions/{id}"] = [(404, SessionErrors.NotFoundCode)],
        ["POST /sessions/{id}/setup"] =
        [
            (404, SessionErrors.NotFoundCode), (409, SessionErrors.NotInSetupCode),
            (409, PlatformErrorCodes.ConcurrencyConflict), (422, BattleshipErrors.WrongFleet)
        ],
        ["POST /sessions/{id}/turns"] =
        [
            (404, SessionErrors.NotFoundCode), (409, SessionErrors.NotInProgressCode), (409, SessionErrors.NotYourTurnCode),
            (409, PlatformErrorCodes.ConcurrencyConflict), (422, StubErrors.InvalidAction), (422, TicTacToeErrors.CellOccupied),
            (422, BattleshipErrors.AlreadyShot), (422, ReversiErrors.IllegalMove)
        ],
        ["GET /admin/sessions/{id}/history"] = [(404, SessionErrors.NotFoundCode)],
        ["POST /admin/sessions/{id}/force-finish"] =
        [
            (404, SessionErrors.NotFoundCode), (409, SessionErrors.NotInProgressCode),
            (409, PlatformErrorCodes.ConcurrencyConflict), (422, SessionErrors.InvalidOutcomeCode)
        ],
        ["POST /admin/sessions/{id}/rollback"] =
        [
            (404, SessionErrors.NotFoundCode), (409, PlatformErrorCodes.ConcurrencyConflict),
            (422, SessionErrors.InvalidTargetStepCode)
        ],
    };

    // The codes of the games' rules no route answers: a game's creation (it happens on the bus, from an invite's proposal),
    // a stored state only the server itself writes, and a setup of a game that has none, which the session's status
    // refuses before the game is asked.
    private static readonly string[] NoRouteAnswers =
    [
        TicTacToeErrors.PlayerCount, TicTacToeErrors.InvalidConfig, TicTacToeErrors.MissingConfig, TicTacToeErrors.NoSetup,
        BattleshipErrors.PlayerCount, BattleshipErrors.InvalidConfig, BattleshipErrors.NotReady,
        ReversiErrors.PlayerCount, ReversiErrors.InvalidConfig, ReversiErrors.NoSetup,
        StubErrors.NoSetup
    ];

    private JsonElement _document;

    [OneTimeSetUp]
    public async Task ReadTheDocument()
    {
        using var client = Anonymous();
        _document = await ApiDocumentChecks.ReadAsync(client);
    }

    [Test]
    public void TheDocument_ShouldKeepThePlatformsForm()
    {
        ApiDocumentChecks.ProblemsOf(_document).ShouldBeNone();
    }

    [Test]
    public void EveryRoute_ShouldDeclareTheRefusalsOfItsDomain() =>
        ApiDocumentChecks.MissingAnswers(_document, DomainRefusals).ShouldBeNone();

    [Test]
    public void EveryCodeOfTheGamesRules_ShouldBeNamedByARoute_ButThoseNoRouteAnswers()
    {
        var named = _document.GetProperty("paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject())
            .SelectMany(operation => operation.Value.GetProperty("responses").EnumerateObject())
            .Where(answer => answer.Value.TryGetProperty(ApiDocumentErrors.CodesExtension, out _))
            .SelectMany(answer => answer.Value.GetProperty(ApiDocumentErrors.CodesExtension).EnumerateArray())
            .Select(code => code.GetString())
            .ToHashSet();

        // Each game's codes are the constants of its errors' class; a proposal's are the bus's alone.
        var games = typeof(StubErrors).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(StubErrors).Namespace && type.Name.EndsWith("Errors", StringComparison.Ordinal)
                && type != typeof(ProposalErrors))
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.IsLiteral))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToList();

        games.Should().NotBeEmpty();
        games.Except(NoRouteAnswers).Where(code => !named.Contains(code)).ShouldBeNone();
    }

    [Test]
    public void ARollbacksTargetStep_ShouldCarryTheEarliestStepInTheDocument()
    {
        var step = _document.GetProperty("components").GetProperty("schemas").GetProperty("RollbackRequest")
            .GetProperty("properties").GetProperty("targetStepNumber");

        step.TryGetProperty("minimum", out var minimum).Should().BeTrue(step.GetRawText());
        minimum.GetDecimal().Should().Be(GameSession.StartStepNumber);
    }
}
