namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// A player's result in a game: <c>Won</c>, <c>Lost</c>, <c>Drew</c>, or <c>Undecided</c> — none, while the game has not
/// ended or when it ended without a result.
/// </summary>
public enum ParticipantStanding
{
    /// <summary>No result for this player (e.g. the game was aborted).</summary>
    Undecided,
    Won,
    Lost,
    Drew
}
