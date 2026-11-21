using Platform.Shared.Kernel.Domain;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Domain.Events;

/// <summary>
/// Raised when a GameSession finishes (processor-signalled, or admin force-finish). Carries the full
/// outcome (kind + reason + per-player results). Mapped to <c>game-service.game-session-finished</c>.
/// </summary>
public sealed record GameSessionFinishedDomainEvent(
    Guid GameSessionId,
    GameEndKind EndKind,
    string? Reason,
    IReadOnlyList<ParticipantResult> Results) : IDomainEvent;
