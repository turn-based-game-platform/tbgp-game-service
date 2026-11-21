using Platform.Shared.Kernel.Domain;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Domain.Events;

/// <summary>
/// Raised when a GameSession starts — at creation for games without a setup phase, or when the last
/// valid setup arrives. Carries each participant's own view of the starting position (<see cref="Views"/>)
/// for the realtime per-player push. Mapped to <c>game-service.game-session-started</c>.
/// </summary>
public sealed record GameSessionStartedDomainEvent(
    Guid GameSessionId,
    string GameType,
    string OriginType,
    Guid OriginId,
    IReadOnlyList<Guid> ParticipantIds,
    Guid FirstTurnParticipantId,
    IReadOnlyList<ParticipantView> Views) : IDomainEvent;
