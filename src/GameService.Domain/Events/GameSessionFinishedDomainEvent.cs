using Platform.Shared.Kernel.Domain;

namespace TurnBasedGame.GameService.Domain.Events;

/// <summary>
/// Raised when a GameSession finishes (player Finish or admin force-finish).
/// Mapped to <c>game-service.game-session-finished</c>.
/// </summary>
public sealed record GameSessionFinishedDomainEvent(
    Guid GameSessionId,
    string FinalStatus,
    IReadOnlyList<Guid> ParticipantIds) : IDomainEvent;
