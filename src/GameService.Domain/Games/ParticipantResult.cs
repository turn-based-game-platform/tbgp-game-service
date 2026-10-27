namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// One participant's result within a <see cref="GameOutcome"/>. <see cref="Rank"/> is 1-based and ties
/// share a rank; <see cref="Score"/> is for points-based games (precise to 0.001). Both are null when
/// the player has no result (an aborted / undecided game).
/// </summary>
public sealed record ParticipantResult(
    Guid PlayerId,
    ParticipantStanding Standing,
    int? Rank = null,
    decimal? Score = null);
