using Platform.Shared.Kernel.Domain;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.GameService.Domain.Entities;

/// <summary>
/// Append-only journal of turns. Never mutated — rollback marks superseded entries
/// with IsSuperseded instead of deleting them.
/// </summary>
public sealed class TurnHistory : Entity<Guid>
{
    public Guid GameSessionId { get; private set; }
    public int StepNumber { get; private set; }
    public Guid ActedByParticipantId { get; private set; }
    public string ActionType { get; private set; } = null!;
    public string? ActionPayload { get; private set; }
    public bool IsSuperseded { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }

    private TurnHistory() { }

    private TurnHistory(Guid id, Guid gameSessionId, int stepNumber, Guid actedByParticipantId, TurnAction action) : base(id)
    {
        GameSessionId = gameSessionId;
        StepNumber = stepNumber;
        ActedByParticipantId = actedByParticipantId;
        ActionType = action.Type;
        ActionPayload = action.Payload;
        OccurredAtUtc = DateTime.UtcNow;
    }

    public static TurnHistory Record(Guid gameSessionId, int stepNumber, Guid actedByParticipantId, TurnAction action)
        => new(GuidV7.NewGuid(), gameSessionId, stepNumber, actedByParticipantId, action);

    public void MarkSuperseded() => IsSuperseded = true;
}
