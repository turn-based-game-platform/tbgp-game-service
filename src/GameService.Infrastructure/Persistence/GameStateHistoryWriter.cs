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
    public async Task WriteTransitionAsync(DbContext context, EntityEntry entry, CancellationToken ct)
    {
        if (entry.Entity is not GameSession session)
        {
            return;
        }

        var db = (GameDbContext)context;

        foreach (var transition in session.StateHistory)
        {
            if (await db.SessionStateHistory.AnyAsync(h => h.Id == transition.Id, ct))
            {
                continue;
            }

            await db.SessionStateHistory.AddAsync(transition, ct);
        }

        foreach (var turn in session.TurnHistory)
        {
            if (await db.TurnHistory.AnyAsync(h => h.Id == turn.Id, ct))
            {
                continue;
            }

            await db.TurnHistory.AddAsync(turn, ct);
        }
    }
}
