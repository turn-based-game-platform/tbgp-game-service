using Microsoft.EntityFrameworkCore;
using Platform.Shared.Infrastructure.Persistence;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Repositories;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Infrastructure.Repositories;

/// <summary>
/// The game lists' queries, each served by an index — built here so that the repositories run them
/// and the list test checks the very same SQL.
/// </summary>
public static class GameListQueries
{
    /// <summary>The order of "my games", mapped to the session's id on the player's own seat.</summary>
    public static readonly ListSpec<GameSessionPlayer> MySeats = new(GameLists.MySessionSorts, p => p.GameSessionId);

    /// <summary>The admin registry's orders, mapped to the session's members.</summary>
    public static readonly ListSpec<GameSession> AdminSessions = new ListSpec<GameSession>(GameLists.AdminSessionSorts, s => s.Id)
        .SortBy(GameLists.FinishedAt, s => s.FinishedAtUtc);

    /// <summary>The order of a session's turns, mapped to the entry's step number.</summary>
    public static readonly ListSpec<TurnHistory> Turns = new ListSpec<TurnHistory>(GameLists.TurnSorts, t => t.Id)
        .SortBy(GameLists.StepNumber, t => t.StepNumber);

    /// <summary>A session's turns — served by <see cref="Data.Configurations.TurnHistoryConfiguration.FeedIndex"/>.</summary>
    public static IQueryable<TurnHistory> TurnFeed(GameDbContext context, Guid sessionId)
        => context.TurnHistory.AsNoTracking().Where(t => t.GameSessionId == sessionId);

    /// <summary>A session's status transitions, the newest first, at most <see cref="GameLists.StateHistoryLimit"/> — by their session's index.</summary>
    public static IQueryable<SessionStateHistory> Transitions(GameDbContext context, Guid sessionId)
        => context.SessionStateHistory.AsNoTracking()
            .Where(s => s.GameSessionId == sessionId)
            .OrderByDescending(s => s.Id)
            .Take(GameLists.StateHistoryLimit);

    /// <summary>
    /// A player's seats, in sessions of a status and a game when they are given — served by
    /// <see cref="Data.Configurations.GameSessionPlayerConfiguration.PlayerSessionsIndex"/>. The cursor runs on the seat: a
    /// comparison on the session's own id cannot reach this index, and a page would walk the sessions from the cursor on
    /// until enough of them were the player's. A player has few sessions, so the two filters are read off those rows.
    /// </summary>
    public static IQueryable<GameSessionPlayer> MySeatsFeed(GameDbContext context, Guid playerId, GameSessionStatus? status, string? gameType)
    {
        var seats = context.GameSessionPlayers.AsNoTracking().Where(p => p.PlayerId == playerId);
        if (status is null && gameType is null)
        {
            return seats;
        }

        var sessions = OfStatusAndGame(context.GameSessions, status, gameType);
        return seats.Where(p => sessions.Any(s => s.Id == p.GameSessionId));
    }

    /// <summary>The sessions with these ids, each with its participants.</summary>
    public static IQueryable<GameSession> SessionsByIds(GameDbContext context, List<Guid> ids)
        => Sessions(context).Where(s => ids.Contains(s.Id));

    /// <summary>
    /// The admin registry: every session, of a status and a game when they are given — served by
    /// <see cref="Data.Configurations.GameSessionConfiguration.StatusIndex"/>,
    /// <see cref="Data.Configurations.GameSessionConfiguration.GameTypeIndex"/> and, for the order by when a game ended,
    /// <see cref="Data.Configurations.GameSessionConfiguration.FinishedIndex"/>.
    /// </summary>
    public static IQueryable<GameSession> AdminRegistry(GameDbContext context, GameSessionStatus? status, string? gameType)
        => OfStatusAndGame(Sessions(context), status, gameType);

    private static IQueryable<GameSession> Sessions(GameDbContext context)
        => context.GameSessions.AsNoTracking().Include(s => s.Participants);

    private static IQueryable<GameSession> OfStatusAndGame(IQueryable<GameSession> sessions, GameSessionStatus? status, string? gameType)
    {
        if (status is not null)
        {
            sessions = sessions.Where(s => s.Status == status);
        }

        return gameType is null ? sessions : sessions.Where(s => s.GameType == gameType);
    }
}
