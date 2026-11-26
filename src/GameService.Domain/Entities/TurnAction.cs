using System.Text.Json;

namespace TurnBasedGame.GameService.Domain.Entities;

/// <summary>
/// A turn action with an optional payload. The type is an open string so game processors can define
/// their own actions (EndTurn, Finish, Move, ...) without touching the core. The payload is the game's
/// move contract as structured JSON (e.g. <c>{"row":1,"col":2}</c>), as the client sent it; absent for
/// EndTurn / Finish. Only the processor reads it — the journal keeps the processor's reading of it.
/// </summary>
public sealed record TurnAction(string Type, JsonElement? Payload = null)
{
    /// <summary>The type of a move — the action that carries the game's move contract.</summary>
    public const string MoveType = "Move";

    public static readonly TurnAction EndTurn = new("EndTurn");
    public static readonly TurnAction Finish = new("Finish");

    public static TurnAction Move(JsonElement? payload) => new(MoveType, payload);
}
