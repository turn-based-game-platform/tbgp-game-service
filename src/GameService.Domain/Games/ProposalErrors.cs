namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// The codes a game proposal is refused with before any game reads it; what a game refuses in its own options is that
/// game's code (its <c>InvalidConfig</c>, <c>PlayerCount</c>).
/// </summary>
public static class ProposalErrors
{
    /// <summary>The proposal is not a JSON object, or its <c>gameType</c> is not a string.</summary>
    public const string Malformed = "Proposal.Malformed";

    /// <summary>No game of the proposed <c>gameType</c> is registered.</summary>
    public const string UnknownGame = "Proposal.UnknownGame";

    /// <summary>The inviter is the invitee: one player cannot take both seats of a game.</summary>
    public const string PlayerSeatedTwice = "Proposal.PlayerSeatedTwice";
}
