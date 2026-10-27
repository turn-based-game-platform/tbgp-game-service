using Platform.Shared.Kernel.Domain;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Domain.Entities;

/// <summary>
/// A player's seat in a game session. TurnOrder determines the initial turn order.
/// When the session finishes, the per-player result (<see cref="Standing"/> / <see cref="Rank"/> /
/// <see cref="Score"/>) is set from the game's <see cref="GameOutcome"/>. The model does not limit N.
/// </summary>
public sealed class GameSessionPlayer : Entity<Guid>
{
    public Guid GameSessionId { get; private set; }
    public Guid PlayerId { get; private set; }
    public int TurnOrder { get; private set; }

    /// <summary>Per-player result, set on finish. <see cref="ParticipantStanding.Undecided"/> until then.</summary>
    public ParticipantStanding Standing { get; private set; } = ParticipantStanding.Undecided;

    /// <summary>1-based placement (ties share a rank); null when undecided.</summary>
    public int? Rank { get; private set; }

    /// <summary>Points for points-based games (precise to 0.001); null otherwise.</summary>
    public decimal? Score { get; private set; }

    private GameSessionPlayer() { }

    private GameSessionPlayer(Guid id, Guid gameSessionId, Guid playerId, int turnOrder) : base(id)
    {
        GameSessionId = gameSessionId;
        PlayerId = playerId;
        TurnOrder = turnOrder;
    }

    public static GameSessionPlayer Create(Guid gameSessionId, Guid playerId, int turnOrder)
        => new(GuidV7.NewGuid(), gameSessionId, playerId, turnOrder);

    /// <summary>Applies this player's slice of the game outcome. Called only by the aggregate root.</summary>
    internal void ApplyResult(ParticipantStanding standing, int? rank, decimal? score)
    {
        Standing = standing;
        Rank = rank;
        Score = score;
    }

    /// <summary>Clears this player's result when a rollback re-opens a finished game. Called only by the aggregate root.</summary>
    internal void ClearResult()
    {
        Standing = ParticipantStanding.Undecided;
        Rank = null;
        Score = null;
    }
}
