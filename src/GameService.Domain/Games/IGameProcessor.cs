using System.Text.Json;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Plugin contract for a concrete game's rules. A processor knows one game type; the orchestrator
/// (<see cref="GameSession"/>) owns lifecycle, turn switching, history, persistence and the generic
/// setup-phase mechanism. Processors are stateless and pure — they receive a <see cref="GameState"/>
/// snapshot (opaque board + config) and return a result. ALL game-specific logic — config meaning,
/// setup/placement and its validation, move legality, win/draw/score, hidden-info filtering — lives
/// here, never in the orchestrator. Everything crossing this boundary is structured JSON
/// (<see cref="JsonElement"/>) in the game's own contracts, in and out; a processor (de)serializes them
/// with the injected platform JSON policy (<see cref="JsonSerializerOptions"/> from <c>AddPlatformJson</c>),
/// never with ad-hoc options of its own. A processor refuses with a
/// <see cref="Platform.Shared.Kernel.Primitives.DomainException"/> whose code is one of its contract's constants and
/// whose kind is the answer: what the game's rules refuse (a move, a setup, an option) is
/// <see cref="Platform.Shared.Kernel.Primitives.DomainErrorKind.Validation"/> (422), what the game's state cannot take
/// now is <see cref="Platform.Shared.Kernel.Primitives.DomainErrorKind.Conflict"/> (409); the orchestrator answers with
/// that kind as it is.
/// </summary>
public interface IGameProcessor
{
    /// <summary>Type key of the game this processor handles (e.g. "stub", "tictactoe", "battleship", "reversi").</summary>
    string GameType { get; }

    /// <summary>
    /// True if the game needs an interactive per-player setup phase before play (e.g. Battleship fleet
    /// placement). When false the session starts immediately with the creation config.
    /// </summary>
    bool RequiresSetup { get; }

    /// <summary>
    /// Builds the session's creation config from the initiator's proposal (the game's own options, e.g.
    /// board size; missing options take the game's defaults) and the seated participants in turn order
    /// (e.g. who plays X). Throws <see cref="Platform.Shared.Kernel.Primitives.DomainException"/> when the
    /// game cannot be played with that many participants.
    /// </summary>
    JsonElement CreateConfig(JsonElement proposedConfig, IReadOnlyList<Guid> participantIds);

    /// <summary>
    /// Validates and applies one player's setup submission (only meaningful when <see cref="RequiresSetup"/>).
    /// Throws <see cref="Platform.Shared.Kernel.Primitives.DomainException"/> on an invalid setup.
    /// Returns the updated opaque state and whether ALL players now have a valid setup (so the
    /// orchestrator may start the game).
    /// </summary>
    SetupResult ApplySetup(GameState state, JsonElement setup, Guid playerId);

    /// <summary>
    /// Applies a turn action for the given player and returns the resulting state transition: the move as this
    /// processor read it (<see cref="TurnResult.Move"/>, what the journal keeps) and, when the game ends, the
    /// <see cref="GameOutcome"/>. Throws <see cref="Platform.Shared.Kernel.Primitives.DomainException"/> on an
    /// invalid move, a field outside the game's move contract among them, and on an action the game does not have.
    /// </summary>
    TurnResult ApplyTurn(GameState state, TurnAction action, Guid playerId);

    /// <summary>
    /// Server-side per-player projection: returns the state as the target player is allowed to see it,
    /// with hidden information stripped, in the game's own view contract. For games with no hidden
    /// information this is the full board. This is the anti-cheat boundary — the client only ever
    /// receives this, never the raw state.
    /// </summary>
    JsonElement GetPlayerView(GameState state, Guid targetPlayerId);
}
