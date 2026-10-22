using Platform.Shared.Kernel.Domain;

namespace TurnBasedGame.GameService.Domain.Events;

/// <summary>
/// Raised when a player makes a turn (EndTurn or Finish).
/// Mapped to <c>game-service.game-turn-made</c>.
/// </summary>
public sealed record GameTurnMadeDomainEvent(
    Guid GameSessionId,
    int StepNumber,
    Guid ActedByParticipantId,
    string Action,
    Guid NextTurnParticipantId) : IDomainEvent;
