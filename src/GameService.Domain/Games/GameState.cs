using System.Text.Json;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Immutable snapshot of a game session's state, passed to a game processor.
/// The processor reads this to decide the outcome of a turn; it never mutates it.
/// <see cref="BoardState"/> is the game-specific state (board, pieces, last move) and
/// <see cref="ConfigJson"/> the creation config — both structured JSON, opaque to the orchestrator and
/// interpreted only by the processor. <see cref="ParticipantIds"/> lists the players in turn order (the first plays
/// first), which a game may give a meaning to — Reversi's first plays Black.
/// </summary>
public sealed record GameState(
    Guid SessionId,
    string GameType,
    IReadOnlyList<Guid> ParticipantIds,
    Guid CurrentTurnParticipantId,
    int CurrentStepNumber,
    JsonElement BoardState,
    JsonElement ConfigJson);
