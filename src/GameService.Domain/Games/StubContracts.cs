namespace TurnBasedGame.GameService.Domain.Games;

// The stub game's contract: it has no config, setup, move or view shapes of its own — only the codes it refuses with
// and how it ends.

/// <summary>The codes the stub game refuses with — part of its contract: the client shows each by its code.</summary>
public static class StubErrors
{
    public const string NoSetup = "Stub.NoSetup";
    public const string InvalidAction = "Stub.InvalidAction";
}

/// <summary>How a stub game ends (<see cref="GameOutcome.Reason"/>).</summary>
public static class StubEndReasons
{
    /// <summary>A player finished the game; the stub has no rules, so nobody wins.</summary>
    public const string Finished = "StubFinish";
}
