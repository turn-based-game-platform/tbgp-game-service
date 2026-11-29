using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NUnit.Framework;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// A session's journals are held to their session by the database itself — the turns and the status transitions,
/// mapped apart from the session: an entry of no session is refused, whatever path writes it.
/// </summary>
[TestFixture]
public sealed class ForeignKeyTests : GameWebAppTestBase
{
    [Test]
    public async Task ATurnOfNoSession_ShouldBeRefusedByTheDatabase()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        db.TurnHistory.Add(TurnHistory.Record(
            Guid.CreateVersion7(), 1, Guid.CreateVersion7(), "EndTurn", null, EmptyJson.Object, null, DateTime.UtcNow));

        await ShouldBeRefusedAsAnOrphanAsync(db);
    }

    [Test]
    public async Task ATransitionOfNoSession_ShouldBeRefusedByTheDatabase()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        db.SessionStateHistory.Add(SessionStateHistory.Record(
            Guid.CreateVersion7(), 0, GameSessionStatus.Setup, GameSessionStatus.InProgress, SessionTransitionType.Normal, null,
            DateTime.UtcNow));

        await ShouldBeRefusedAsAnOrphanAsync(db);
    }

    private static async Task ShouldBeRefusedAsAnOrphanAsync(GameDbContext db) =>
        (await FluentActions.Awaiting(() => db.SaveChangesAsync()).Should().ThrowAsync<DbUpdateException>())
            .Which.InnerException.Should().BeOfType<PostgresException>()
            .Which.SqlState.Should().Be(PostgresErrorCodes.ForeignKeyViolation);
}
