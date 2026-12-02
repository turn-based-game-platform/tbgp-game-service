using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Kernel.Serialization;
using Platform.Shared.Security;
using Platform.Shared.Testing;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// HTTP-level tests for the game endpoints: participant ownership on reads, turn
/// error mapping, admin-scope enforcement (401 anonymous, 403 non-admin), structured JSON in and out
/// (moves / setups as objects, board / config as objects), and the per-player view on every player read.
/// </summary>
[TestFixture]
public sealed class GameEndpointsTests : GameWebAppTestBase
{
    [Test]
    public async Task GetSession_AsParticipant_Returns200()
    {
        var inviter = Guid.CreateVersion7();
        var session = await SeedSessionAsync(inviter, Guid.CreateVersion7());

        using var client = AsPlayer(inviter);
        var response = await client.GetAsync($"/sessions/{session.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto = await response.Content.ReadFromJsonAsync<SessionDto>();
        dto!.Id.Should().Be(session.Id);
    }

    [Test]
    public async Task GetSession_AsNonParticipant_Returns404()
    {
        var session = await SeedSessionAsync(Guid.CreateVersion7(), Guid.CreateVersion7());

        using var client = AsPlayer(Guid.CreateVersion7()); // a stranger
        var response = await client.GetAsync($"/sessions/{session.Id}");

        await response.ShouldBeProblemAsync(HttpStatusCode.NotFound, DomainErrors.GameSession.NotFoundCode);
    }

    [Test]
    public async Task GetSession_Anonymous_Returns401()
    {
        var session = await SeedSessionAsync(Guid.CreateVersion7(), Guid.CreateVersion7());

        using var client = Anonymous();
        var response = await client.GetAsync($"/sessions/{session.Id}");

        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, UserContext.UnauthenticatedErrorCode);
    }

    // A subject that names no account — the empty id — is no caller: every route refuses it as the platform does.
    [Test]
    public async Task ASubjectOfTheEmptyId_ShouldBeUnauthenticated()
    {
        using var client = AsPlayer(Guid.Empty);
        var response = await client.GetAsync("/sessions/mine");

        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, UserContext.UnauthenticatedErrorCode);
    }

    [Test]
    public async Task MakeTurn_InvalidAction_Returns400()
    {
        var inviter = Guid.CreateVersion7();
        var session = await SeedSessionAsync(inviter, Guid.CreateVersion7());

        using var client = AsPlayer(inviter); // inviter moves first
        var response = await client.PostAsJsonAsync($"/sessions/{session.Id}/turns", new { action = "Bogus" });

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "General.BadRequest");
        var error = problem.GetProperty("errors").EnumerateArray().Single();
        error.GetProperty("field").GetString().Should().Be("action", "the typed field names itself when it fails to bind");
        error.GetProperty("code").GetString().Should().Be("Request.InvalidJson");
    }

    [TestCase(1)] // a number that names a member
    [TestCase(7)] // a number that names none
    public async Task MakeTurn_ActionAsANumber_Returns400_OnTheActionField(int number)
    {
        var inviter = Guid.CreateVersion7();
        var session = await SeedSessionAsync(inviter, Guid.CreateVersion7());

        using var client = AsPlayer(inviter);
        var response = await client.PostAsJsonAsync($"/sessions/{session.Id}/turns", new { action = number });

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "General.BadRequest");
        var error = problem.GetProperty("errors").EnumerateArray().Single();
        error.GetProperty("field").GetString().Should().Be("action");
        error.GetProperty("code").GetString().Should().Be("Request.InvalidJson");
    }

    [Test]
    public async Task MakeTurn_NotYourTurn_Returns409()
    {
        var inviter = Guid.CreateVersion7();
        var invitee = Guid.CreateVersion7();
        var session = await SeedSessionAsync(inviter, invitee);

        using var client = AsPlayer(invitee); // it is the inviter's turn
        var response = await client.PostAsJsonAsync($"/sessions/{session.Id}/turns", new { action = "EndTurn" });

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, DomainErrors.GameSession.NotYourTurnCode);
    }

    // The document carries the bound for a client's form; the validator is what holds it.
    [Test]
    public async Task Rollback_BeforeTheGameBegan_Returns400_OnTheTargetStepField()
    {
        var session = await SeedSessionAsync(Guid.CreateVersion7(), Guid.CreateVersion7());

        using var client = AsAdmin(Guid.CreateVersion7());
        var response = await client.PostAsJsonAsync(
            $"/admin/sessions/{session.Id}/rollback", new { targetStepNumber = GameSession.StartStepNumber - 1 });

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "General.Validation");
        var error = problem.GetProperty("errors").EnumerateArray().Single();
        error.GetProperty("field").GetString().Should().Be("targetStepNumber");
        error.GetProperty("code").GetString().Should().Be("Validation.GreaterThanOrEqual");
    }

    [Test]
    public async Task GetSession_ReturnsBoardAndConfig_AsJsonObjects_NotEncodedStrings()
    {
        var x = Guid.CreateVersion7();
        var o = Guid.CreateVersion7();
        var session = await SeedSessionAsync(TicTacToeProcessor.GameTypeKey, J(new TicTacToeProposal(3)), x, o);

        using var client = AsPlayer(x);
        var body = await client.GetFromJsonAsync<JsonElement>($"/sessions/{session.Id}");

        body.GetProperty("boardState").ValueKind.Should().Be(JsonValueKind.Object);
        body.GetProperty("configJson").ValueKind.Should().Be(JsonValueKind.Object);
        body.GetProperty("boardState").Deserialize<TicTacToeView>(Json)!.Size.Should().Be(3);
    }

    [Test]
    public async Task MakeTurn_WithAJsonObjectPayload_IsAppliedToTheBoard()
    {
        var x = Guid.CreateVersion7();
        var o = Guid.CreateVersion7();
        var session = await SeedSessionAsync(TicTacToeProcessor.GameTypeKey, J(new TicTacToeProposal(3)), x, o);

        using var client = AsPlayer(x);
        var move = await client.PostAsJsonAsync($"/sessions/{session.Id}/turns",
            new { action = "Move", payload = new { row = 1, col = 1 } });

        move.StatusCode.Should().Be(HttpStatusCode.NoContent, await move.Content.ReadAsStringAsync());
        var body = await client.GetFromJsonAsync<JsonElement>($"/sessions/{session.Id}");
        body.GetProperty("boardState").Deserialize<TicTacToeView>(Json)!.Cells[4].Should().Be("X");
    }

    [Test]
    public async Task MakeTurn_OutsideTheBoard_Returns422_WithTheProcessorsCode()
    {
        var x = Guid.CreateVersion7();
        var session = await SeedSessionAsync(TicTacToeProcessor.GameTypeKey, J(new TicTacToeProposal(3)), x, Guid.CreateVersion7());

        using var client = AsPlayer(x);
        var response = await client.PostAsJsonAsync($"/sessions/{session.Id}/turns",
            new { action = "Move", payload = new { row = 9, col = 9 } });

        await response.ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, TicTacToeErrors.OutOfBounds);
    }

    [Test]
    public async Task MakeTurn_WithAFieldBeyondTheMoveContract_Returns422_AndLeavesTheBoardAsItWas()
    {
        var x = Guid.CreateVersion7();
        var session = await SeedSessionAsync(TicTacToeProcessor.GameTypeKey, J(new TicTacToeProposal(3)), x, Guid.CreateVersion7());

        using var client = AsPlayer(x);
        var response = await client.PostAsJsonAsync($"/sessions/{session.Id}/turns",
            new { action = "Move", payload = new { row = 1, col = 1, note = "kept" } });

        await response.ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, TicTacToeErrors.InvalidMove);
        var body = await client.GetFromJsonAsync<JsonElement>($"/sessions/{session.Id}");
        body.GetProperty("boardState").Deserialize<TicTacToeView>(Json)!.Cells.Should().OnlyContain(c => c == null);
    }

    [Test]
    public async Task SubmitSetup_WithAJsonObjectFleet_IsAccepted_AndShownInTheOwnView()
    {
        var a = Guid.CreateVersion7();
        var session = await SeedSessionAsync(BattleshipProcessor.GameTypeKey, J(new BattleshipConfig(10)), a, Guid.CreateVersion7());

        using var client = AsPlayer(a);
        var setup = await client.PostAsJsonAsync($"/sessions/{session.Id}/setup", new { setup = Fleet() });

        setup.StatusCode.Should().Be(HttpStatusCode.NoContent, await setup.Content.ReadAsStringAsync());
        var body = await client.GetFromJsonAsync<JsonElement>($"/sessions/{session.Id}");
        var view = body.GetProperty("boardState").Deserialize<BattleshipView>(Json)!;
        view.You!.Ships.Should().HaveCount(10);
        view.SetupComplete.Should().BeFalse("the opponent has not placed a fleet yet");
    }

    [Test]
    public async Task GetMySessions_GivesEachPlayerTheirOwnView_NeverTheOpponentsFleet()
    {
        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();
        var session = await SeedSessionAsync(BattleshipProcessor.GameTypeKey, J(new BattleshipConfig(10)), a, b);
        using (var asA = AsPlayer(a))
        {
            (await asA.PostAsJsonAsync($"/sessions/{session.Id}/setup", new { setup = Fleet() })).EnsureSuccessStatusCode();
        }

        using var asB = AsPlayer(b);
        var listing = await asB.GetFromJsonAsync<JsonElement>("/sessions/mine");

        var board = listing.GetProperty("items").EnumerateArray().Single(s => s.GetProperty("id").GetGuid() == session.Id).GetProperty("boardState");
        board.GetRawText().Should().NotContain("ships", "A's fleet is hidden from B in the listing too");
        board.Deserialize<BattleshipView>(Json)!.You.Should().BeNull("B has not placed a fleet");
    }

    [Test]
    public async Task AdminSessions_AsAdmin_Returns200()
    {
        using var client = AsAdmin(Guid.CreateVersion7());
        var response = await client.GetAsync("/admin/sessions");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Test]
    public async Task AdminSessions_AsNonAdmin_Returns403()
    {
        using var client = AsPlayer(Guid.CreateVersion7());
        var response = await client.GetAsync("/admin/sessions");

        await response.ShouldBeProblemAsync(HttpStatusCode.Forbidden, "General.Forbidden");
    }

    [Test]
    public async Task AdminSessions_Anonymous_Returns401()
    {
        using var client = Anonymous();
        var response = await client.GetAsync("/admin/sessions");

        await response.ShouldBeProblemAsync(HttpStatusCode.Unauthorized, UserContext.UnauthenticatedErrorCode);
    }

    private sealed record SessionDto(Guid Id, string Status);

    private static readonly JsonSerializerOptions Json = PlatformJson.CreateDefault();

    private static JsonElement J<T>(T value) => JsonSerializer.SerializeToElement(value, Json);

    // A valid classic 10x10 fleet (1x4, 2x3, 3x2, 4x1), non-touching, on rows 0/2/4 — built from the contract.
    internal static BattleshipSetup Fleet() => new(new List<IReadOnlyList<CellCoord>>
    {
        new[] { new CellCoord(0, 0), new CellCoord(0, 1), new CellCoord(0, 2), new CellCoord(0, 3) },
        new[] { new CellCoord(0, 5), new CellCoord(0, 6), new CellCoord(0, 7) },
        new[] { new CellCoord(2, 0), new CellCoord(2, 1), new CellCoord(2, 2) },
        new[] { new CellCoord(2, 4), new CellCoord(2, 5) },
        new[] { new CellCoord(4, 0), new CellCoord(4, 1) },
        new[] { new CellCoord(4, 3), new CellCoord(4, 4) },
        new[] { new CellCoord(0, 9) },
        new[] { new CellCoord(2, 7) },
        new[] { new CellCoord(2, 9) },
        new[] { new CellCoord(4, 6) }
    });
}
