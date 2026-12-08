using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using NUnit.Framework;
using Platform.Shared.Kernel.Serialization;
using Platform.Shared.Testing;
using TurnBasedGame.GameService.Application.Logging;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// The game's business lines, read as the platform writes them: a game's start, its end and how, an admin's force-finish
/// and rollback each write one line naming the session, and a refused action writes none.
/// </summary>
[TestFixture]
public sealed class GameBusinessLogTests : GameWebAppTestBase
{
    protected override void ConfigureTestServices(IServiceCollection services) =>
        services.AddLogging(logging => logging.AddFakeLogging());

    private static readonly JsonSerializerOptions Json = PlatformJson.CreateDefault();

    [Test]
    public async Task AGameWithASetup_ShouldWriteItsStart_WhenTheLastFleetIsPlaced()
    {
        TestLog.Arrange("a Battleship game in setup");
        var alice = Guid.CreateVersion7();
        var bob = Guid.CreateVersion7();
        var proposal = JsonSerializer.SerializeToElement(new BattleshipConfig(10), Json);
        var session = await SeedSessionAsync(BattleshipProcessor.GameTypeKey, proposal, alice, bob);

        TestLog.Act("Alice places her fleet, then Bob his");
        await PlaceFleetAsync(alice, session.Id);
        var afterTheFirst = Lines(nameof(GameLog.GameStarted), session.Id);
        await PlaceFleetAsync(bob, session.Id);

        TestLog.Assert("no line after the first fleet, one after the last");
        afterTheFirst.Should().BeEmpty();
        var started = Lines(nameof(GameLog.GameStarted), session.Id).Should().ContainSingle().Subject;
        started.Level.Should().Be(LogLevel.Information);
        started.StructuredState.Should().Contain(new KeyValuePair<string, string?>("GameType", BattleshipProcessor.GameTypeKey));
    }

    [Test]
    public async Task AWonGame_ShouldWriteItsEnd_WithHowItEnded()
    {
        TestLog.Arrange("Tic-Tac-Toe, X one move from winning");
        var x = Guid.CreateVersion7();
        var o = Guid.CreateVersion7();
        var proposal = JsonSerializer.SerializeToElement(new TicTacToeProposal(3), Json);
        var session = await SeedSessionAsync(TicTacToeProcessor.GameTypeKey, proposal, x, o);
        await MoveAsync(x, session.Id, 0, 0);
        await MoveAsync(o, session.Id, 1, 0);
        await MoveAsync(x, session.Id, 0, 1);
        await MoveAsync(o, session.Id, 1, 1);

        TestLog.Act("X completes the row");
        await MoveAsync(x, session.Id, 0, 2);

        TestLog.Assert("one line, and the end kind on it");
        Lines(nameof(GameLog.GameEnded), session.Id).Should().ContainSingle()
            .Which.StructuredState.Should().Contain(new KeyValuePair<string, string?>("EndKind", nameof(GameEndKind.Decided)));
    }

    [Test]
    public async Task AForceFinish_ShouldWriteItsLine_WithTheVerdict_AndNotAnEnd()
    {
        var session = await SeedSessionAsync(Guid.CreateVersion7(), Guid.CreateVersion7());

        using var admin = AsAdmin(Guid.CreateVersion7());
        var response = await admin.PostAsJsonAsync($"/admin/sessions/{session.Id}/force-finish", new { endKind = nameof(GameEndKind.Draw) });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync());
        Lines(nameof(GameLog.GameForceFinished), session.Id).Should().ContainSingle()
            .Which.StructuredState.Should().Contain(new KeyValuePair<string, string?>("EndKind", nameof(GameEndKind.Draw)));
        Lines(nameof(GameLog.GameEnded), session.Id).Should().BeEmpty();
    }

    [Test]
    public async Task ARollback_ShouldWriteItsLine_WithTheStep()
    {
        var alice = Guid.CreateVersion7();
        var bob = Guid.CreateVersion7();
        var session = await SeedSessionAsync(alice, bob);
        await EndTurnAsync(alice, session.Id);
        await EndTurnAsync(bob, session.Id);

        using var admin = AsAdmin(Guid.CreateVersion7());
        var response = await admin.PostAsJsonAsync($"/admin/sessions/{session.Id}/rollback", new { targetStepNumber = 1 });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync());
        Lines(nameof(GameLog.GameRolledBack), session.Id).Should().ContainSingle()
            .Which.StructuredState.Should().Contain(new KeyValuePair<string, string?>("StepNumber", "1"));
    }

    [Test]
    public async Task ARefusedTurn_ShouldWriteNoLine()
    {
        var session = await SeedSessionAsync(Guid.CreateVersion7(), Guid.CreateVersion7());
        var bob = session.Participants.Single(p => p.TurnOrder == 1).PlayerId;

        using var client = AsPlayer(bob); // it is the other player's turn
        var response = await client.PostAsJsonAsync($"/sessions/{session.Id}/turns", new { action = "Finish" });

        await response.ShouldBeProblemAsync(HttpStatusCode.Conflict, DomainErrors.GameSession.NotYourTurnCode);
        Lines(nameof(GameLog.GameEnded), session.Id).Should().BeEmpty();
    }

    private async Task PlaceFleetAsync(Guid player, Guid sessionId)
    {
        using var client = AsPlayer(player);
        var response = await client.PostAsJsonAsync($"/sessions/{sessionId}/setup", new { setup = GameEndpointsTests.Fleet() });
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());
    }

    private async Task MoveAsync(Guid player, Guid sessionId, int row, int col)
    {
        using var client = AsPlayer(player);
        var response = await client.PostAsJsonAsync($"/sessions/{sessionId}/turns", new { action = "Move", payload = new { row, col } });
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());
    }

    private async Task EndTurnAsync(Guid player, Guid sessionId)
    {
        using var client = AsPlayer(player);
        (await client.PostAsJsonAsync($"/sessions/{sessionId}/turns", new { action = "EndTurn" })).EnsureSuccessStatusCode();
    }

    /// <summary>The business lines of that name about that session.</summary>
    private List<FakeLogRecord> Lines(string name, Guid sessionId) =>
        [.. Factory.Services.GetFakeLogCollector().GetSnapshot().Where(record => record.Id.Name == name
            && record.StructuredState != null
            && record.StructuredState.Contains(new KeyValuePair<string, string?>("SessionId", sessionId.ToString())))];
}
