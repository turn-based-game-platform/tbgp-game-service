using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NUnit.Framework;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Infrastructure.Data;
using TurnBasedGame.GameService.Infrastructure.Data.Configurations;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// The keys the code relies on are held by the database itself — one session per invite, one seat per player in a
/// session: a duplicate is refused by its unique index, whatever path writes it.
/// </summary>
[TestFixture]
public sealed class UniqueIndexTests : GameWebAppTestBase
{
    [Test]
    public async Task ASecondSessionOfOneInvite_ShouldBeRefusedByTheDatabase()
    {
        var first = await SeedSessionAsync(Guid.CreateVersion7(), Guid.CreateVersion7());

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        var stub = scope.ServiceProvider.GetRequiredService<IGameProcessorRegistry>().Get(StubGameProcessor.GameTypeKey);
        db.GameSessions.Add(GameSession.CreateFromInvite(
            stub, first.OriginId, EmptyJson.Object, Guid.CreateVersion7(), Guid.CreateVersion7(), DateTime.UtcNow));

        await ShouldBeRefusedByAsync(db, ModelIndexes.On<GameSession>(db, nameof(GameSession.OriginType), nameof(GameSession.OriginId)));
    }

    [Test]
    public async Task ASecondSeatOfOnePlayerInASession_ShouldBeRefusedByTheDatabase()
    {
        var player = Guid.CreateVersion7();
        var session = await SeedSessionAsync(player, Guid.CreateVersion7());

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        db.GameSessionPlayers.Add(GameSessionPlayer.Create(session.Id, player, session.Participants.Count));

        await ShouldBeRefusedByAsync(db, GameSessionPlayerConfiguration.PlayerSessionsIndex);
    }

    private static async Task ShouldBeRefusedByAsync(GameDbContext db, string index)
    {
        var violation = (await FluentActions.Awaiting(() => db.SaveChangesAsync()).Should().ThrowAsync<DbUpdateException>())
            .Which.InnerException.Should().BeOfType<PostgresException>().Subject;
        violation.SqlState.Should().Be(PostgresErrorCodes.UniqueViolation);
        violation.ConstraintName.Should().Be(index);
    }
}
