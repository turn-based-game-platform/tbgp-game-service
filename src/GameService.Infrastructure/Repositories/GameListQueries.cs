using Microsoft.EntityFrameworkCore;
using Platform.Shared.Infrastructure.Persistence;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Repositories;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Infrastructure.Repositories;

/// <summary>
/// The game lists' queries, each served by an index (<c>lists.en.md</c>) — built here so that the repositories run them
/// and the list test checks the very same SQL.
/// </summary>
public static class GameListQueries
{
    /// <summary>The order of "my games", mapped to the session's id.</summary>
    public static readonly ListSpec<GameSession> MySessions = new(GameLists.MySessionSorts, s => s.Id);

    /// <summary>
    /// A player's sessions, of a status and a game when they are given — served by
    /// <see cref="Data.Configurations.GameSessionPlayerConfiguration.PlayerSessionsIndex"/>: a player has few sessions, so
    /// the two filters are read off those rows.
    /// </summary>
    public static IQueryable<GameSession> MySessionsFeed(GameDbContext context, Guid playerId, GameSessionStatus? status, string? gameType)
    {
        IQueryable<GameSession> sessions = context.GameSessions.AsNoTracking()
            .Include(s => s.Participants)
            .Where(s => s.Participants.Any(p => p.PlayerId == playerId));
        if (status is not null)
        {
            sessions = sessions.Where(s => s.Status == status);
        }

        return gameType is null ? sessions : sessions.Where(s => s.GameType == gameType);
    }
}
