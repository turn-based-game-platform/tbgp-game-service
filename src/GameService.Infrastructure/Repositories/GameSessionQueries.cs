using Microsoft.EntityFrameworkCore;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Infrastructure.Repositories;

/// <summary>
/// The lookups of one session, each served by an index — built here so that the repository runs them and the plan test
/// checks the very same SQL.
/// </summary>
public static class GameSessionQueries
{
    /// <summary>A session with its seats: the session by its primary key, its seats by their session's index.</summary>
    public static IQueryable<GameSession> WithSeats(GameDbContext context, Guid sessionId)
        => context.GameSessions.Include(s => s.Participants).Where(s => s.Id == sessionId);

    /// <summary>The session of an origin (one per accepted invite), by the unique index on the origin.</summary>
    public static IQueryable<GameSession> OfOrigin(GameDbContext context, GameSessionOriginType originType, Guid originId)
        => context.GameSessions.Where(s => s.OriginType == originType && s.OriginId == originId);
}
