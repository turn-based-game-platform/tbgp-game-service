using System.Text.Json;
using Platform.Shared.Kernel.Domain;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.GameService.Domain.Entities;

/// <summary>
/// Append-only journal of turns. Never mutated — rollback marks superseded entries
/// with IsSuperseded instead of deleting them. Each entry keeps the board it produced and whose turn
/// came next, so a rollback to that step restores the game exactly as it stood right after it.
/// </summary>
public sealed class TurnHistory : Entity<Guid>
{
    public Guid GameSessionId { get; private set; }
    public int StepNumber { get; private set; }
    public Guid ActedByParticipantId { get; private set; }
    public string ActionType { get; private set; } = null!;

    /// <summary>
    /// The move as the game's processor read it — its own move contract, never the client's text; null for EndTurn /
    /// Finish.
    /// </summary>
    public JsonElement? ActionPayload { get; private set; }

    /// <summary>The board right after this turn — what a rollback to this step restores.</summary>
    public JsonElement BoardStateAfter { get; private set; }

    /// <summary>Whose turn it was right after this turn; null when this turn finished the game.</summary>
    public Guid? NextTurnParticipantId { get; private set; }

    public bool IsSuperseded { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }

    private TurnHistory() { }

    private TurnHistory(
        Guid id, Guid gameSessionId, int stepNumber, Guid actedByParticipantId, string actionType, JsonElement? move,
        JsonElement boardStateAfter, Guid? nextTurnParticipantId, DateTime occurredAtUtc) : base(id)
    {
        GameSessionId = gameSessionId;
        StepNumber = stepNumber;
        ActedByParticipantId = actedByParticipantId;
        ActionType = actionType;
        ActionPayload = move;
        BoardStateAfter = boardStateAfter;
        NextTurnParticipantId = nextTurnParticipantId;
        OccurredAtUtc = occurredAtUtc;
    }

    /// <summary>
    /// Journals a turn made at <paramref name="occurredAtUtc"/>: its action, the move as the processor read it
    /// (<see cref="Games.TurnResult.Move"/>), the board it produced and whose turn came next.
    /// </summary>
    public static TurnHistory Record(
        Guid gameSessionId, int stepNumber, Guid actedByParticipantId, string actionType, JsonElement? move,
        JsonElement boardStateAfter, Guid? nextTurnParticipantId, DateTime occurredAtUtc)
        => new(GuidV7.NewGuid(), gameSessionId, stepNumber, actedByParticipantId, actionType, move, boardStateAfter,
            nextTurnParticipantId, occurredAtUtc);

    public void MarkSuperseded() => IsSuperseded = true;
}
