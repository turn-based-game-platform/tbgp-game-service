using MediatR;
using Platform.Shared.Caching;
using TurnBasedGame.GameService.Application.Caching;
using TurnBasedGame.GameService.Application.Dto;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Queries.GetSession;

public sealed class GetSessionQueryHandler(
    IGameSessionRepository repository,
    IGameProcessorRegistry processorRegistry,
    IPlatformCache cache)
    : IRequestHandler<GetSessionQuery, GameSessionDto?>
{
    public async Task<GameSessionDto?> Handle(GetSessionQuery query, CancellationToken ct)
    {
        var key = GameSessionCacheKeys.ById(query.SessionId);

        var dto = await cache.GetAsync<GameSessionDto>(key, ct);
        if (dto is null)
        {
            var session = await repository.GetByIdAsync(query.SessionId, ct);
            if (session is null)
            {
                return null; // do not cache misses
            }

            dto = GameSessionDto.FromEntity(session);
            await cache.SetAsync(key, dto, GameSessionCacheKeys.Ttl, ct);
        }

        // Authorize on the (possibly cached) DTO so a non-participant gets 404 and the
        // cache never leaks another player's session (spec §2.3).
        if (!dto.Participants.Any(p => p.PlayerId == query.RequestingPlayerId))
        {
            return null;
        }

        // Project the board to what THIS player is allowed to see (the processor strips hidden info —
        // e.g. an opponent's un-hit ships). Computed per-request, never cached: the view is per-player.
        return dto.ForPlayer(processorRegistry, query.RequestingPlayerId);
    }
}
