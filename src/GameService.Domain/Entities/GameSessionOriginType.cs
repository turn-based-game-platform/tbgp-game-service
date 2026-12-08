namespace TurnBasedGame.GameService.Domain.Entities;

/// <summary>
/// What a game session was created from: <c>Invite</c> — an invite accepted in a conversation; <c>Matchmaking</c> —
/// reserved, nothing creates a session from it yet.
/// </summary>
public enum GameSessionOriginType
{
    Invite,
    Matchmaking
}
