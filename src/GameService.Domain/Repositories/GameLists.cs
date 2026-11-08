using Platform.Shared.Kernel.Paging;

namespace TurnBasedGame.GameService.Domain.Repositories;

/// <summary>The orders the game lists declare — each backed by an index.</summary>
public static class GameLists
{
    /// <summary>"My games": a feed by id — a UUIDv7, so in the order the sessions were created — newest first.</summary>
    public static readonly ListSortSpec MySessionSorts = new([], "-" + ListSort.Id);
}
