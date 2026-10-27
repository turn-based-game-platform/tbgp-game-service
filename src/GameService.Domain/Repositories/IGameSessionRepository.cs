using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Domain.Repositories;

public interface IGameSessionRepository
{
    Task<GameSession?> GetByIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Loads a session together with its turn and state journals (mapped apart from the aggregate), for
    /// operations that read the journal — a rollback restores the board recorded there.
    /// </summary>
    Task<GameSession?> GetByIdWithJournalAsync(Guid id, CancellationToken ct = default);
    Task<List<GameSession>> GetByParticipantIdAsync(Guid playerId, CancellationToken ct = default);
    Task<List<GameSession>> GetActiveAsync(CancellationToken ct = default);
    Task AddAsync(GameSession session, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}
