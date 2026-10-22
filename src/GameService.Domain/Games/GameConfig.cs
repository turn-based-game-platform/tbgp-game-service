namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Game-specific configuration, chosen when the session starts. Stored as JSON in
/// the session and passed to the processor. For Tic-Tac-Toe it carries the board
/// size and which player is X (moves first) vs O.
/// </summary>
public sealed record GameConfig(
    string GameType,
    string ConfigJson = "{}");
