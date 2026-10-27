using Platform.Shared.Kernel.Domain;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Domain.Events;

/// <summary>
/// Raised when a player makes a turn (EndTurn, Finish or a game move). Carries a per-participant
/// server-filtered view of the resulting state (<see cref="Views"/>) for the realtime per-player push.
/// Mapped to <c>game-service.game-turn-made</c>.
/// </summary>
public sealed record GameTurnMadeDomainEvent(
    Guid GameSessionId,
    string GameType,
    int StepNumber,
    Guid ActedByParticipantId,
    string Action,
    Guid NextTurnParticipantId,
    IReadOnlyList<ParticipantView> Views) : IDomainEvent;
