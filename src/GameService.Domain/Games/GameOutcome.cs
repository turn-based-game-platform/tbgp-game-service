namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// The result of a finished game — authored by the game processor (the orchestrator never decides a
/// result, it only persists and publishes it). Covers a single winner, several winners / points, a
/// draw, and an undefined (aborted) result.
/// <para>
/// <see cref="Reason"/> is an open, game- or platform-specific code for display / history / admin only.
/// The orchestrator NEVER branches on it — it branches on <see cref="Kind"/>.
/// </para>
/// </summary>
public sealed record GameOutcome(
    GameEndKind Kind,
    IReadOnlyList<ParticipantResult> Results,
    string? Reason = null)
{
    /// <summary>One clear winner; everyone else loses. Reason e.g. "AllShipsSunk", "ThreeInARow".</summary>
    public static GameOutcome SingleWinner(Guid winner, IEnumerable<Guid> losers, string? reason = null)
    {
        var results = new List<ParticipantResult> { new(winner, ParticipantStanding.Won, Rank: 1) };
        results.AddRange(losers.Select(l => new ParticipantResult(l, ParticipantStanding.Lost, Rank: 2)));
        return new GameOutcome(GameEndKind.Decided, results, reason);
    }

    /// <summary>A legitimate draw — all players equal, no winner. Reason e.g. "BoardFull".</summary>
    public static GameOutcome Draw(IEnumerable<Guid> players, string? reason = null)
        => new(GameEndKind.Draw,
               players.Select(p => new ParticipantResult(p, ParticipantStanding.Drew, Rank: 1)).ToList(),
               reason);

    /// <summary>Interrupted — no result for anyone. Reason e.g. "AdminForceFinish", "Abandoned".</summary>
    public static GameOutcome Aborted(IEnumerable<Guid> players, string? reason = null)
        => new(GameEndKind.Aborted,
               players.Select(p => new ParticipantResult(p, ParticipantStanding.Undecided)).ToList(),
               reason);

    /// <summary>
    /// Ranked / points result for N players: rank 1 (possibly tied → several winners) is Won, the rest
    /// Lost. Pass (playerId, rank, score?) per participant; ties share a rank. For a true all-equal
    /// result use <see cref="Draw"/> instead.
    /// </summary>
    public static GameOutcome Ranked(IEnumerable<(Guid PlayerId, int Rank, decimal? Score)> standings, string? reason = null)
        => new(GameEndKind.Decided,
               standings.Select(s => new ParticipantResult(
                   s.PlayerId,
                   s.Rank == 1 ? ParticipantStanding.Won : ParticipantStanding.Lost,
                   s.Rank,
                   s.Score)).ToList(),
               reason);
}
