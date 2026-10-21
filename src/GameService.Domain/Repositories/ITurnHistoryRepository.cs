using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Domain.Repositories;

public interface ITurnHistoryRepository
{
    Task<List<TurnHistory>> GetBySessionIdAsync(Guid sessionId, CancellationToken ct = default);
    Task<List<SessionStateHistory>> GetStateHistoryBySessionIdAsync(Guid sessionId, CancellationToken ct = default);
}
