using MediatR;
using Platform.Shared.Caching;
using TurnBasedGame.GameService.Application.Caching;
using TurnBasedGame.GameService.Application.Dto;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Queries.GetSession;

public sealed class GetSessionQueryHandler(
    IGameSessionRepository repository,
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
        return dto.Participants.Any(p => p.PlayerId == query.RequestingPlayerId) ? dto : null;
    }
}
