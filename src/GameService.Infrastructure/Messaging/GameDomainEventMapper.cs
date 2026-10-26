using Platform.Shared.Contracts;
using TurnBasedGame.Contracts.GameService;
using Platform.Shared.Infrastructure.Persistence;
using Platform.Shared.Kernel.Domain;
using TurnBasedGame.GameService.Domain.Events;

namespace TurnBasedGame.GameService.Infrastructure.Messaging;

/// <summary>
/// Maps game domain events to their integration event shapes.
/// The envelope (EventId, OccurredAtUtc, TraceId, CorrelationId) is filled by the
/// <see cref="DomainEventDispatcherInterceptor"/>, not here.
/// </summary>
public sealed class GameDomainEventMapper : IDomainEventMapper
{
    public IntegrationEvent? Map(IDomainEvent domainEvent) => domainEvent switch
    {
        GameSessionStartedDomainEvent e => new GameSessionStartedEvent
        {
            GameSessionId = e.GameSessionId,
            OriginType = e.OriginType,
            OriginId = e.OriginId,
            ParticipantIds = e.ParticipantIds,
            FirstTurnParticipantId = e.FirstTurnParticipantId
        },
        GameTurnMadeDomainEvent e => new GameTurnMadeEvent
        {
            GameSessionId = e.GameSessionId,
            StepNumber = e.StepNumber,
            ActedByParticipantId = e.ActedByParticipantId,
            Action = e.Action,
            NextTurnParticipantId = e.NextTurnParticipantId
        },
        // TODO (contracts bump): enrich GameSessionFinishedEvent with the full outcome
        // (EndKind + Reason + per-player results). For now project to the current shape.
        GameSessionFinishedDomainEvent e => new GameSessionFinishedEvent
        {
            GameSessionId = e.GameSessionId,
            FinalStatus = e.EndKind.ToString(),
            ParticipantIds = e.Results.Select(r => r.PlayerId).ToList()
        },
        _ => null
    };
}
