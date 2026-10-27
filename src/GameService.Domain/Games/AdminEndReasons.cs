namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// The <see cref="GameOutcome.Reason"/> codes an admin force-finish records. Display / history only, like
/// the processors' own codes — the orchestrator never branches on a reason, only on the end kind.
/// </summary>
public static class AdminEndReasons
{
    /// <summary>Force-finished with no result (the default when the admin names no outcome).</summary>
    public const string ForceFinish = "AdminForceFinish";

    /// <summary>Force-finished as a draw.</summary>
    public const string Draw = "AdminDraw";

    /// <summary>Force-finished by awarding the win to one participant.</summary>
    public const string Award = "AdminAward";
}
