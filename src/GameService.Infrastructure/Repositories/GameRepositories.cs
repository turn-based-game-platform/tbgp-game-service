using Microsoft.EntityFrameworkCore;
using Platform.Shared.Infrastructure.Persistence;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Repositories;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Infrastructure.Repositories;

public sealed class GameSessionRepository(GameDbContext context) : IGameSessionRepository
{
    public async Task<GameSession?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await context.GameSessions
            .Include(s => s.Participants)
            .FirstOrDefaultAsync(s => s.Id == id, ct);

    public async Task<GameSession?> GetByIdWithJournalAsync(Guid id, CancellationToken ct = default)
    {
        var session = await GetByIdAsync(id, ct);
        if (session is null)
        {
            return null;
        }

        // Tracked on purpose: a rollback marks entries superseded, and those updates must be saved.
        var turns = await context.TurnHistory.Where(t => t.GameSessionId == id).ToListAsync(ct);
        var states = await context.SessionStateHistory.Where(s => s.GameSessionId == id).ToListAsync(ct);
        session.LoadJournal(turns, states);
        return session;
    }

    public async Task<CursorPage<GameSession>> GetPageByParticipantAsync(
        Guid playerId, CursorPageRequest page, GameSessionStatus? status = null, string? gameType = null, CancellationToken ct = default)
    {
        var seats = await GameListQueries.MySeatsFeed(context, playerId, status, gameType).ToCursorPageAsync(GameListQueries.MySeats, page, ct);
        var ids = seats.Items.Select(seat => seat.GameSessionId).ToList();
        var sessions = await GameListQueries.SessionsByIds(context, ids).ToDictionaryAsync(session => session.Id, ct);
        return seats.Map(seat => sessions[seat.GameSessionId]);
    }

    public Task<OffsetPage<GameSession>> GetRegistryPageAsync(
        OffsetPageRequest page, GameSessionStatus? status = null, string? gameType = null, CancellationToken ct = default)
        => GameListQueries.AdminRegistry(context, status, gameType).ToOffsetPageAsync(GameListQueries.AdminSessions, page, ct);

    public async Task<bool> ExistsForOriginAsync(GameSessionOriginType originType, Guid originId, CancellationToken ct = default)
        => await context.GameSessions.AnyAsync(s => s.OriginType == originType && s.OriginId == originId, ct);

    public async Task AddAsync(GameSession session, CancellationToken ct = default)
        => await context.GameSessions.AddAsync(session, ct);

    public async Task SaveChangesAsync(CancellationToken ct = default)
        => await context.SaveChangesAsync(ct);
}

public sealed class TurnHistoryRepository(GameDbContext context) : ITurnHistoryRepository
{
    public Task<CursorPage<TurnHistory>> GetPageBySessionIdAsync(Guid sessionId, CursorPageRequest page, CancellationToken ct = default)
        => GameListQueries.TurnFeed(context, sessionId).ToCursorPageAsync(GameListQueries.Turns, page, ct);

    public async Task<List<SessionStateHistory>> GetStateHistoryBySessionIdAsync(Guid sessionId, CancellationToken ct = default)
        => await context.SessionStateHistory
            .AsNoTracking()
            .Where(s => s.GameSessionId == sessionId)
            .OrderByDescending(s => s.Id)
            .Take(GameLists.StateHistoryLimit)
            .ToListAsync(ct);
}
