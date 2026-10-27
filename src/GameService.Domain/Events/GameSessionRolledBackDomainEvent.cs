using Platform.Shared.Kernel.Domain;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Domain.Events;

/// <summary>
/// Raised when an admin rolls a session back to an earlier step. The session is in progress again
/// (a finished game is re-opened) with the board and turn as they stood right after that step; carries
/// each participant's own view of that restored state for the realtime per-player push.
/// Mapped to <c>game-service.game-session-rolled-back</c>.
/// </summary>
public sealed record GameSessionRolledBackDomainEvent(
    Guid GameSessionId,
    string GameType,
    int StepNumber,
    Guid CurrentTurnParticipantId,
    IReadOnlyList<ParticipantView> Views) : IDomainEvent;
