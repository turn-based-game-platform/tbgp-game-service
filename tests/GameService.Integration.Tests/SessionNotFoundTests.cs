using System.Net;
using System.Net.Http.Json;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// A session that is missing and one that is someone else's answer the same 404 with one code, on reads and commands
/// alike: a stranger learns nothing of a game that is not theirs (a 403 would say it exists). An admin asking for the
/// history of a session that is not there is told so, not given an empty one.
/// </summary>
[TestFixture]
public sealed class SessionNotFoundTests : GameWebAppTestBase
{
    private const string NotFoundCode = DomainErrors.GameSession.NotFoundCode;

    [Test]
    public async Task ASession_MissingOrSomeoneElses_ShouldBeOneNotFound()
    {
        TestLog.Arrange("a game in progress and one in setup, both of other players; a stranger and an admin");
        var inProgress = await SeedSessionAsync(Guid.CreateVersion7(), Guid.CreateVersion7());
        var inSetup = await SeedSessionAsync(BattleshipProcessor.GameTypeKey, EmptyJson.Object, Guid.CreateVersion7(), Guid.CreateVersion7());
        var missing = Guid.CreateVersion7();
        using var stranger = AsPlayer(Guid.CreateVersion7());
        using var admin = AsAdmin(Guid.CreateVersion7());

        TestLog.Act("read, play and set up each, as the stranger; ask the history of the missing one, as the admin");
        var answers = new[]
        {
            await stranger.GetAsync($"/sessions/{missing}"),
            await stranger.GetAsync($"/sessions/{inProgress.Id}"),
            await stranger.PostAsJsonAsync($"/sessions/{missing}/turns", new { action = "EndTurn" }),
            await stranger.PostAsJsonAsync($"/sessions/{inProgress.Id}/turns", new { action = "EndTurn" }),
            await stranger.PostAsJsonAsync($"/sessions/{missing}/setup", new { setup = new { ships = Array.Empty<object>() } }),
            await stranger.PostAsJsonAsync($"/sessions/{inSetup.Id}/setup", new { setup = new { ships = Array.Empty<object>() } }),
            await admin.GetAsync($"/admin/sessions/{missing}/history"),
        };

        TestLog.Assert("every answer is the same 404 with the session's not-found code");
        await answers.ShouldAllBeProblemsAsync(HttpStatusCode.NotFound, NotFoundCode);
    }
}
