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

    public Task<CursorPage<GameSession>> GetPageByParticipantAsync(
        Guid playerId, CursorPageRequest page, GameSessionStatus? status = null, string? gameType = null, CancellationToken ct = default)
        => GameListQueries.MySessionsFeed(context, playerId, status, gameType).ToCursorPageAsync(GameListQueries.MySessions, page, ct);

    public async Task<List<GameSession>> GetActiveAsync(CancellationToken ct = default)
        => await context.GameSessions
            .AsNoTracking()
            .Include(s => s.Participants)
            .Where(s => s.Status == GameSessionStatus.InProgress)
            .OrderByDescending(s => s.CreatedAtUtc)
            .ToListAsync(ct);

    public async Task<bool> ExistsForOriginAsync(GameSessionOriginType originType, Guid originId, CancellationToken ct = default)
        => await context.GameSessions.AnyAsync(s => s.OriginType == originType && s.OriginId == originId, ct);

    public async Task AddAsync(GameSession session, CancellationToken ct = default)
        => await context.GameSessions.AddAsync(session, ct);

    public async Task SaveChangesAsync(CancellationToken ct = default)
        => await context.SaveChangesAsync(ct);
}

public sealed class TurnHistoryRepository(GameDbContext context) : ITurnHistoryRepository
{
    public async Task<List<TurnHistory>> GetBySessionIdAsync(Guid sessionId, CancellationToken ct = default)
        => await context.TurnHistory
            .AsNoTracking()
            .Where(t => t.GameSessionId == sessionId)
            .OrderBy(t => t.StepNumber)
            .ToListAsync(ct);

    public async Task<List<SessionStateHistory>> GetStateHistoryBySessionIdAsync(Guid sessionId, CancellationToken ct = default)
        => await context.SessionStateHistory
            .AsNoTracking()
            .Where(s => s.GameSessionId == sessionId)
            .OrderBy(s => s.StepNumber)
            .ToListAsync(ct);
}
