using Platform.Shared.Kernel.Paging;

namespace TurnBasedGame.GameService.Domain.Repositories;

/// <summary>The orders the game lists declare — each backed by an index.</summary>
public static class GameLists
{
    public const string FinishedAt = "finishedAt";
    public const string StepNumber = "stepNumber";

    /// <summary>
    /// The most status transitions a session's history lists — a start, an end and one per rollback, so a handful in
    /// practice; the newest come first.
    /// </summary>
    public const int StateHistoryLimit = ListLimits.MaxLimit;

    /// <summary>"My games": a feed by id — a UUIDv7, so in the order the sessions were created — newest first.</summary>
    public static readonly ListSortSpec MySessionSorts = new([], "-" + ListSort.Id);

    /// <summary>The admin registry: newest first unless the admin names another order.</summary>
    public static readonly ListSortSpec AdminSessionSorts = new([FinishedAt], "-" + ListSort.Id);

    /// <summary>A session's turns: a feed by step number, from the first move.</summary>
    public static readonly ListSortSpec TurnSorts = new([StepNumber], StepNumber);
}
