using Platform.Shared.Kernel.Paging;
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

    /// <summary>
    /// A page of a player's sessions, in the order <see cref="GameLists.MySessionSorts"/> allows, narrowed to a status
    /// and a game when they are given.
    /// </summary>
    Task<CursorPage<GameSession>> GetPageByParticipantAsync(
        Guid playerId, CursorPageRequest page, GameSessionStatus? status = null, string? gameType = null, CancellationToken ct = default);

    /// <summary>
    /// A page of the admin registry — every session, in the order <see cref="GameLists.AdminSessionSorts"/> allows,
    /// narrowed to a status and a game when they are given.
    /// </summary>
    Task<OffsetPage<GameSession>> GetRegistryPageAsync(
        OffsetPageRequest page, GameSessionStatus? status = null, string? gameType = null, CancellationToken ct = default);

    /// <summary>
    /// Whether a session was already created from this origin (e.g. this accepted invite) — the business key
    /// that makes creating one idempotent under at-least-once delivery.
    /// </summary>
    Task<bool> ExistsForOriginAsync(GameSessionOriginType originType, Guid originId, CancellationToken ct = default);

    /// <summary>Adds a new session; the caller's unit of work (the context's one save) writes it.</summary>
    Task AddAsync(GameSession session, CancellationToken ct = default);
}
