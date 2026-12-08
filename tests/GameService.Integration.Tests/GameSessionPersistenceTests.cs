using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Kernel.Serialization;
using Platform.Shared.Testing;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>What a session is saved as and read back from a fresh scope, where nothing is left tracked to hide a gap.</summary>
[TestFixture]
public sealed class GameSessionPersistenceTests : GameWebAppTestBase
{
    private static readonly JsonSerializerOptions Json = PlatformJson.CreateDefault();

    [Test]
    public async Task Participants_ShouldLoadWithTheirSession_InTheirSeats()
    {
        var inviter = Guid.CreateVersion7();
        var invitee = Guid.CreateVersion7();
        var seeded = await SeedSessionAsync(inviter, invitee);

        using var scope = Factory.Services.CreateScope();
        var session = await scope.ServiceProvider.GetRequiredService<IGameSessionRepository>().GetByIdAsync(seeded.Id);

        session!.Participants.Select(p => p.PlayerId).Should().Equal(inviter, invitee);
        session.Participants.Should().OnlyContain(p => p.GameSessionId == seeded.Id);
    }

    // The database returns a session's seats by their keys; a game reads its players by turn order — Reversi's first
    // plays Black — so a reloaded game keeps its colours whichever seat's key sorts first.
    [Test]
    public async Task AReloadedGame_ShouldReadItsSeatsInTurnOrder_WhicheverKeySortsFirst()
    {
        TestLog.Arrange("a reversi game whose first in turn order holds the seat with the later key");
        var session = await SeedSessionAsync(
            ReversiProcessor.GameTypeKey, EmptyJson.Object, Guid.CreateVersion7(), Guid.CreateVersion7());
        var black = await GiveTheFirstTurnToTheLaterKeyAsync(session.Id);

        TestLog.Act("Black plays an opening move only Black has");
        using var client = AsPlayer(black);
        var move = await client.PostAsJsonAsync($"/sessions/{session.Id}/turns",
            new { action = "Move", payload = new { row = 2, col = 3 } });

        TestLog.Assert("the move is taken as Black's");
        move.StatusCode.Should().Be(HttpStatusCode.NoContent, await move.Content.ReadAsStringAsync());
        var body = await client.GetFromJsonAsync<JsonElement>($"/sessions/{session.Id}");
        var board = body.GetProperty("boardState").Deserialize<ReversiView>(Json)!;
        board.Cells[(2 * board.Size) + 3].Should().Be("B");
    }

    // The seats keep their keys: the first turn order — and the turn with it — moves to the seat whose key sorts last.
    private async Task<Guid> GiveTheFirstTurnToTheLaterKeyAsync(Guid sessionId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        var seats = await db.GameSessionPlayers.AsNoTracking()
            .Where(p => p.GameSessionId == sessionId).OrderBy(p => p.Id).ToListAsync();
        var (earlier, later) = (seats[0], seats[1]);

        await db.GameSessionPlayers.Where(p => p.Id == later.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.TurnOrder, 0));
        await db.GameSessionPlayers.Where(p => p.Id == earlier.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.TurnOrder, 1));
        await db.GameSessions.Where(s => s.Id == sessionId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.CurrentTurnParticipantId, (Guid?)later.PlayerId));
        return later.PlayerId;
    }
}
