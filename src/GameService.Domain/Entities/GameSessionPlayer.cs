using Platform.Shared.Kernel.Domain;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.GameService.Domain.Entities;

/// <summary>
/// A player's seat in a game session. TurnOrder determines round-robin turn
/// switching. MVP has exactly 2 players; the model does not limit N.
/// </summary>
public sealed class GameSessionPlayer : Entity<Guid>
{
    public Guid GameSessionId { get; private set; }
    public Guid PlayerId { get; private set; }
    public int TurnOrder { get; private set; }

    private GameSessionPlayer() { }

    private GameSessionPlayer(Guid id, Guid gameSessionId, Guid playerId, int turnOrder) : base(id)
    {
        GameSessionId = gameSessionId;
        PlayerId = playerId;
        TurnOrder = turnOrder;
    }

    public static GameSessionPlayer Create(Guid gameSessionId, Guid playerId, int turnOrder)
        => new(GuidV7.NewGuid(), gameSessionId, playerId, turnOrder);
}
