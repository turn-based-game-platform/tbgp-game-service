using Platform.Shared.Kernel.Domain;

namespace TurnBasedGame.GameService.Domain.Events;

/// <summary>
/// Raised when a GameSession is created and started (from InviteAccepted).
/// Mapped to <c>game-service.game-session-started</c>.
/// </summary>
public sealed record GameSessionStartedDomainEvent(
    Guid GameSessionId,
    string OriginType,
    Guid OriginId,
    IReadOnlyList<Guid> ParticipantIds,
    Guid FirstTurnParticipantId) : IDomainEvent;
