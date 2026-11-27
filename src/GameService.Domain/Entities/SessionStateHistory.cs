using Platform.Shared.Kernel.Domain;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.GameService.Domain.Entities;

/// <summary>
/// Append-only journal of session status transitions, including rollback annotations.
/// </summary>
public sealed class SessionStateHistory : Entity<Guid>
{
    public Guid GameSessionId { get; private set; }
    public int StepNumber { get; private set; }
    public GameSessionStatus FromStatus { get; private set; }
    public GameSessionStatus ToStatus { get; private set; }
    public SessionTransitionType TransitionType { get; private set; }
    public bool IsSuperseded { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }
    public Guid? TriggeredBy { get; private set; }

    private SessionStateHistory() { }

    private SessionStateHistory(
        Guid id,
        Guid gameSessionId,
        int stepNumber,
        GameSessionStatus fromStatus,
        GameSessionStatus toStatus,
        SessionTransitionType transitionType,
        Guid? triggeredBy,
        DateTime occurredAtUtc) : base(id)
    {
        GameSessionId = gameSessionId;
        StepNumber = stepNumber;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        TransitionType = transitionType;
        TriggeredBy = triggeredBy;
        OccurredAtUtc = occurredAtUtc;
    }

    /// <summary>Journals a transition that happened at <paramref name="occurredAtUtc"/>.</summary>
    public static SessionStateHistory Record(
        Guid gameSessionId,
        int stepNumber,
        GameSessionStatus fromStatus,
        GameSessionStatus toStatus,
        SessionTransitionType transitionType,
        Guid? triggeredBy,
        DateTime occurredAtUtc)
        => new(GuidV7.NewGuid(), gameSessionId, stepNumber, fromStatus, toStatus, transitionType, triggeredBy, occurredAtUtc);

    public void MarkSuperseded() => IsSuperseded = true;
}
