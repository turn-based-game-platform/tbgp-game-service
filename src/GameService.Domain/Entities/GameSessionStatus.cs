namespace TurnBasedGame.GameService.Domain.Entities;

/// <summary>
/// A game session's phase: <c>Setup</c> — the players place what their game asks for before play, only in a game that
/// has a setup; <c>InProgress</c> — in play; <c>Finished</c> — ended, however it ended.
/// </summary>
public enum GameSessionStatus
{
    Setup,
    InProgress,
    Finished
}
