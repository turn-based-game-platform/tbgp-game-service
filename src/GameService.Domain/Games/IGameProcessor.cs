using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Plugin contract for a concrete game's turn logic. A game processor knows the
/// rules of one game type; the orchestrator (GameSession) owns lifecycle, turn
/// switching, history and persistence. Processors are stateless and pure — they
/// receive a <see cref="GameState"/> snapshot and return a <see cref="TurnResult"/>.
/// </summary>
public interface IGameProcessor
{
    /// <summary>Type key of the game this processor handles (e.g. "stub", "tictactoe").</summary>
    string GameType { get; }

    /// <summary>
    /// Applies a turn action for the given player and returns the resulting state
    /// transition, including the updated board state. Throws
    /// <see cref="Platform.Shared.Kernel.Primitives.DomainException"/> on an invalid move.
    /// </summary>
    TurnResult ApplyTurn(GameState state, TurnAction action, Guid playerId);
}
