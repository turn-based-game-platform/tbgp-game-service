using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// The two ways a game's processor refuses, each of its own kind: what the game's rules refuse — a move, a setup, an
/// option — is <see cref="DomainErrorKind.Validation"/> (422); what the game's state cannot take now is
/// <see cref="DomainErrorKind.Conflict"/> (409). The orchestrator answers with the kind as it is.
/// </summary>
internal static class GameRefusal
{
    /// <summary>The game's rules refuse what was sent (422).</summary>
    public static DomainException Illegal(string code, string message, IReadOnlyDictionary<string, object>? parameters = null)
        => new(code, message, parameters, DomainErrorKind.Validation);

    /// <summary>The game's state cannot take the request now (409).</summary>
    public static DomainException Conflict(string code, string message, IReadOnlyDictionary<string, object>? parameters = null)
        => new(code, message, parameters, DomainErrorKind.Conflict);
}
