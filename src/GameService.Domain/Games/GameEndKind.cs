namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// How a game ended, whatever the game: <c>Decided</c> — with a winner, one or several; <c>Draw</c> — no winner, every
/// player equal; <c>Aborted</c> — no result (an admin's abort, a player abandoning it). The reason, in the game's words, is
/// carried apart.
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
