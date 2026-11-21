namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>One participant's standing in a finished game.</summary>
public enum ParticipantStanding
{
    /// <summary>No result for this player (e.g. the game was aborted).</summary>
    Undecided,
    Won,
    Lost,
    Drew
}
