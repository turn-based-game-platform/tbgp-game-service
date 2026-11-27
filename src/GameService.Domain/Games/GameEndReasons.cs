namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// The <see cref="GameOutcome.Reason"/> codes every game shares. Display / history only, like each game's own
/// (its contract's end reasons) and the admin's (<see cref="AdminEndReasons"/>).
/// </summary>
public static class GameEndReasons
{
    /// <summary>A player ended the game early (the <c>Finish</c> action), with no result for anyone.</summary>
    public const string Finished = "Finished";
}
