using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Domain.Repositories;

public interface IGameSessionRepository
{
    Task<GameSession?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<List<GameSession>> GetByParticipantIdAsync(Guid playerId, CancellationToken ct = default);
    Task<List<GameSession>> GetActiveAsync(CancellationToken ct = default);
    Task AddAsync(GameSession session, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
