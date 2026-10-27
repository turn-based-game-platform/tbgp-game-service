namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// How a game session ended — the platform-level, game-agnostic classification the orchestrator
/// branches on. The human-readable reason (game- or platform-specific) is carried separately.
/// </summary>
public enum GameEndKind
{
    /// <summary>At least one winner (one or several); losers/ranks follow in the results.</summary>
    Decided,

    /// <summary>Ended legitimately with no winner — all players equal.</summary>
    Draw,

    /// <summary>Interrupted — no sporting result (admin abort, abandonment, timeout, error).</summary>
    Aborted
}
