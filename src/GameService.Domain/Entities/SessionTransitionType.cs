namespace TurnBasedGame.GameService.Domain.Entities;

/// <summary>
/// What moved a session's status: <c>Normal</c> — play itself, the game's start and the turn that ended it;
/// <c>RolledBackTo</c> — an admin's rollback; <c>ForceFinished</c> — an admin ending the game.
/// </summary>
public enum SessionTransitionType
{
    Normal,
    RolledBackTo,
    ForceFinished
}
