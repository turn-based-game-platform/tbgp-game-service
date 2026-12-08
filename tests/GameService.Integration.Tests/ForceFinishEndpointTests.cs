using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.GameService.Domain.Errors;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// An admin ends a game with a verdict over HTTP: no body aborts it (no result), a draw ends it equal, an award
/// makes the named player the winner. An inconsistent verdict is a 400 on its field; a winner who is not seated
/// is refused by the game (422).
/// </summary>
[TestFixture]
public sealed class ForceFinishEndpointTests : GameWebAppTestBase
{
    [Test]
    public async Task NoBody_ShouldAbortTheGame()
    {
        TestLog.Arrange("a game in progress");
        var (sessionId, inviter, _) = await GameInProgressAsync();

        TestLog.Act("an admin ends it without a verdict");
        var response = await AsAdmin(Guid.CreateVersion7()).PostAsync($"/admin/sessions/{sessionId}/force-finish", null);

        TestLog.Assert("finished, aborted, nobody won");
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var game = await ReadAsync(sessionId, inviter);
        game.GetProperty("status").GetString().Should().Be("Finished");
        game.GetProperty("endKind").GetString().Should().Be("Aborted");
        Standings(game).Values.Should().AllBe("Undecided");
    }

    [Test]
    public async Task Award_ShouldMakeTheNamedPlayerTheWinner()
    {
        TestLog.Arrange("a game in progress");
        var (sessionId, inviter, invitee) = await GameInProgressAsync();

        TestLog.Act("an admin awards the win to the invitee");
        var response = await AsAdmin(Guid.CreateVersion7()).PostAsJsonAsync(
            $"/admin/sessions/{sessionId}/force-finish", new { endKind = "Decided", winnerId = invitee });

        TestLog.Assert("decided by the admin: the invitee won, the inviter lost");
        response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync());
        var game = await ReadAsync(sessionId, inviter);
        game.GetProperty("endKind").GetString().Should().Be("Decided");
        game.GetProperty("endReason").GetString().Should().Be("AdminAward");
        Standings(game).Should().Equal(new Dictionary<Guid, string> { [inviter] = "Lost", [invitee] = "Won" });
    }

    [Test]
    public async Task Draw_ShouldEndTheGameEqual()
    {
        TestLog.Arrange("a game in progress");
        var (sessionId, inviter, _) = await GameInProgressAsync();

        TestLog.Act("an admin declares a draw");
        var response = await AsAdmin(Guid.CreateVersion7()).PostAsJsonAsync(
            $"/admin/sessions/{sessionId}/force-finish", new { endKind = "Draw" });

        TestLog.Assert("a draw by the admin: both players drew");
        response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync());
        var game = await ReadAsync(sessionId, inviter);
        game.GetProperty("endKind").GetString().Should().Be("Draw");
        game.GetProperty("endReason").GetString().Should().Be("AdminDraw");
        Standings(game).Values.Should().AllBe("Drew");
    }

    [TestCase("Decided", false, "Validation.NotNull")]
    [TestCase("Draw", true, "Validation.Null")]
    [TestCase(null, true, "Validation.Null")]
    public async Task InconsistentVerdict_ShouldBe400_OnTheWinnerField(string? endKind, bool withWinner, string code)
    {
        var (sessionId, inviter, _) = await GameInProgressAsync();

        var response = await AsAdmin(Guid.CreateVersion7()).PostAsJsonAsync(
            $"/admin/sessions/{sessionId}/force-finish", new { endKind, winnerId = withWinner ? inviter : (Guid?)null });

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "General.Validation");
        var error = problem.GetProperty("errors").EnumerateArray().Single();
        error.GetProperty("field").GetString().Should().Be("winnerId");
        error.GetProperty("code").GetString().Should().Be(code);
    }

    [Test]
    public async Task UnknownEndKind_ShouldBe400_OnTheEndKindField()
    {
        var (sessionId, _, _) = await GameInProgressAsync();

        var response = await AsAdmin(Guid.CreateVersion7()).PostAsJsonAsync(
            $"/admin/sessions/{sessionId}/force-finish", new { endKind = "Bogus" });

        var problem = await response.ShouldBeProblemAsync(HttpStatusCode.BadRequest, "General.BadRequest");
        var error = problem.GetProperty("errors").EnumerateArray().Single();
        error.GetProperty("field").GetString().Should().Be("endKind");
        error.GetProperty("code").GetString().Should().Be("Request.InvalidJson");
    }

    [Test]
    public async Task AwardToAStranger_ShouldBeRefusedByTheGame()
    {
        var (sessionId, _, _) = await GameInProgressAsync();

        var response = await AsAdmin(Guid.CreateVersion7()).PostAsJsonAsync(
            $"/admin/sessions/{sessionId}/force-finish", new { endKind = "Decided", winnerId = Guid.CreateVersion7() });

        await response.ShouldBeProblemAsync(HttpStatusCode.UnprocessableEntity, DomainErrors.GameSession.InvalidOutcomeCode);
    }

    private async Task<(Guid SessionId, Guid Inviter, Guid Invitee)> GameInProgressAsync()
    {
        var inviter = Guid.CreateVersion7();
        var invitee = Guid.CreateVersion7();
        var session = await SeedSessionAsync(inviter, invitee);
        return (session.Id, inviter, invitee);
    }

    private async Task<JsonElement> ReadAsync(Guid sessionId, Guid participant)
    {
        using var client = AsPlayer(participant);
        return await client.GetFromJsonAsync<JsonElement>($"/sessions/{sessionId}");
    }

    private static Dictionary<Guid, string> Standings(JsonElement game) => game.GetProperty("participants").EnumerateArray()
        .ToDictionary(p => p.GetProperty("playerId").GetGuid(), p => p.GetProperty("standing").GetString()!);
}
