using Platform.Shared.Kernel.Paging;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Domain.Repositories;

public interface ITurnHistoryRepository
{
    /// <summary>A page of a session's turns, in the order <see cref="GameLists.TurnSorts"/> allows.</summary>
    Task<CursorPage<TurnHistory>> GetPageBySessionIdAsync(Guid sessionId, CursorPageRequest page, CancellationToken ct = default);

    /// <summary>A session's status transitions, the newest first, at most <see cref="GameLists.StateHistoryLimit"/>.</summary>
    Task<List<SessionStateHistory>> GetStateHistoryBySessionIdAsync(Guid sessionId, CancellationToken ct = default);
}
