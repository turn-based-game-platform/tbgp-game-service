using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Platform.Shared.Infrastructure.Persistence;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Infrastructure.Persistence;

/// <summary>
/// Writes session state transitions to the append-only <c>session_state_history</c>
/// journal and turn records to <c>turn_history</c>. Invoked by the platform
/// <see cref="StateHistoryInterceptor"/> for every added/modified <see cref="GameSession"/>
/// (an <c>IStatefulEntity</c>).
/// </summary>
public sealed class GameStateHistoryWriter : IStateHistoryWriter
{
    public Task WriteTransitionAsync(DbContext context, EntityEntry entry, CancellationToken ct)
    {
        if (entry.Entity is not GameSession session)
        {
            return Task.CompletedTask;
        }

        // An entry the context does not track yet is new; one it tracks (recorded before, or the journal a rollback
        // loaded) is already there. The tracker answers, not the database, row by row.
        var db = (GameDbContext)context;
        AddUntracked(context, db.SessionStateHistory, session.StateHistory);
        AddUntracked(context, db.TurnHistory, session.TurnHistory);
        return Task.CompletedTask;
    }

    private static void AddUntracked<T>(DbContext context, DbSet<T> journal, IEnumerable<T> entries) where T : class
    {
        foreach (var entry in entries)
        {
            if (context.Entry(entry).State == EntityState.Detached)
            {
                journal.Add(entry);
            }
        }
    }
}
