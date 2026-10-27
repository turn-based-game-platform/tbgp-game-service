using Platform.Shared.Contracts;
using TurnBasedGame.Contracts.GameService;
using Platform.Shared.Infrastructure.Persistence;
using Platform.Shared.Kernel.Domain;
using TurnBasedGame.GameService.Domain.Events;
using TurnBasedGame.GameService.Domain.Games;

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
            GameType = e.GameType,
            OriginType = e.OriginType,
            OriginId = e.OriginId,
            ParticipantIds = e.ParticipantIds,
            FirstTurnParticipantId = e.FirstTurnParticipantId,
            Views = ToContract(e.Views)
        },
        GameTurnMadeDomainEvent e => new GameTurnMadeEvent
        {
            GameSessionId = e.GameSessionId,
            GameType = e.GameType,
            StepNumber = e.StepNumber,
            ActedByParticipantId = e.ActedByParticipantId,
            Action = e.Action,
            NextTurnParticipantId = e.NextTurnParticipantId,
            Views = ToContract(e.Views)
        },
        GameSessionRolledBackDomainEvent e => new GameSessionRolledBackEvent
        {
            GameSessionId = e.GameSessionId,
            GameType = e.GameType,
            StepNumber = e.StepNumber,
            CurrentTurnParticipantId = e.CurrentTurnParticipantId,
            Views = ToContract(e.Views)
        },
        GameSessionFinishedDomainEvent e => new GameSessionFinishedEvent
        {
            GameSessionId = e.GameSessionId,
            FinalStatus = e.EndKind.ToString(),
            Reason = e.Reason,
            ParticipantIds = e.Results.Select(r => r.PlayerId).ToList(),
            Results = e.Results
                .Select(r => new GameParticipantResult(r.PlayerId, r.Standing.ToString(), r.Rank, r.Score))
                .ToList()
        },
        _ => null
    };

    // Each view is forwarded untouched — structured JSON, already filtered per player by the processor.
    private static List<GameParticipantView> ToContract(IReadOnlyList<ParticipantView> views)
        => views.Select(v => new GameParticipantView(v.PlayerId, v.View)).ToList();
}
