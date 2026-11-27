using MediatR;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Application.Caching;
using TurnBasedGame.GameService.Application.Dto;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Queries.GetSession;

public sealed class GetSessionQueryHandler(
    IGameSessionRepository repository,
    IGameProcessorRegistry processorRegistry,
    IPlatformCache cache)
    : IRequestHandler<GetSessionQuery, Result<GameSessionDto>>
{
    public async Task<Result<GameSessionDto>> Handle(GetSessionQuery query, CancellationToken ct)
    {
        // Read through the cache; a session that does not exist is not cached.
        var dto = await cache.GetOrSetAsync<GameSessionDto?>(
            GameSessionCacheKeys.ById(query.SessionId),
            async token => await repository.GetByIdAsync(query.SessionId, token) is { } session
                ? GameSessionDto.FromEntity(session)
                : null,
            GameSessionCacheKeys.Ttl,
            ct);

        // Authorize on the (possibly cached) DTO so a non-participant is answered as for a missing session and the
        // cache never leaks another player's session.
        if (dto is null || !dto.Participants.Any(p => p.PlayerId == query.RequestingPlayerId))
        {
            return DomainErrors.GameSession.NotFound(query.SessionId);
        }

        // Project the board to what THIS player is allowed to see (the processor strips hidden info —
        // e.g. an opponent's un-hit ships). Computed per-request, never cached: the view is per-player.
        return dto.ForPlayer(processorRegistry, query.RequestingPlayerId);
    }
}
