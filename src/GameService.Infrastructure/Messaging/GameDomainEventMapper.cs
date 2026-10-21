using Platform.Shared.Contracts;
using Platform.Shared.Contracts.GameService;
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
        GameSessionFinishedDomainEvent e => new GameSessionFinishedEvent
        {
            GameSessionId = e.GameSessionId,
            FinalStatus = e.FinalStatus,
            ParticipantIds = e.ParticipantIds
        },
        _ => null
    };
}
