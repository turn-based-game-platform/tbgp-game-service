using Platform.Shared.Kernel.Domain;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.GameService.Domain.Entities;

/// <summary>
/// A player participating in a game session. TurnOrder determines round-robin turn
/// switching. MVP has exactly 2 participants; the model does not limit N.
/// </summary>
public sealed class SessionParticipant : Entity<Guid>
{
    public Guid GameSessionId { get; private set; }
    public Guid PlayerId { get; private set; }
    public int TurnOrder { get; private set; }

    private SessionParticipant() { }

    private SessionParticipant(Guid id, Guid gameSessionId, Guid playerId, int turnOrder) : base(id)
    {
        GameSessionId = gameSessionId;
        PlayerId = playerId;
        TurnOrder = turnOrder;
    }

    public static SessionParticipant Create(Guid gameSessionId, Guid playerId, int turnOrder)
        => new(GuidV7.NewGuid(), gameSessionId, playerId, turnOrder);
}