namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Outcome of applying a turn by a game processor. The orchestrator uses this to
/// advance the session (switch turn, finish, record history). <see cref="NewBoardState"/>
/// is the processor's updated game state, persisted back into the session as an
/// opaque JSON blob. When <see cref="IsFinished"/> is true the processor sets
/// <see cref="Outcome"/> (win/draw/aborted + per-player results); the orchestrator persists it.
/// </summary>
public sealed record TurnResult(
    Guid NextTurnParticipantId,
    bool IsFinished,
    string NewBoardState,
    GameOutcome? Outcome = null);
