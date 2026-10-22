namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Immutable snapshot of a game session's state, passed to a game processor.
/// The processor reads this to decide the outcome of a turn; it never mutates it.
/// <see cref="BoardState"/> is the game-specific state (board, pieces, last move)
/// serialized as JSON — opaque to the orchestrator, interpreted only by the processor.
/// </summary>
public sealed record GameState(
    Guid SessionId,
    string GameType,
    IReadOnlyList<Guid> ParticipantIds,
    Guid CurrentTurnParticipantId,
    int CurrentStepNumber,
    string BoardState,
    string ConfigJson);
