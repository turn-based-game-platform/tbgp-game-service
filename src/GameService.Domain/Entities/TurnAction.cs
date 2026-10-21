namespace TurnBasedGame.GameService.Domain.Entities;

/// <summary>
/// A turn action with an optional JSON payload. The type is an open string so game
/// processors can define their own actions (EndTurn, Finish, Move, ...) without
/// touching the core. Payload is JSON (e.g. {"row":1,"col":2} for a move).
/// </summary>
public sealed record TurnAction(string Type, string? Payload = null)
{
    public static readonly TurnAction EndTurn = new("EndTurn");
    public static readonly TurnAction Finish = new("Finish");

    public static TurnAction Move(string payload) => new("Move", payload);
}
