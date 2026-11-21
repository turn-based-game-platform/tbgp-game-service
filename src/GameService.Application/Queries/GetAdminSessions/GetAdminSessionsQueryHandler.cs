using MediatR;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.GameService.Application.Dto;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Queries.GetAdminSessions;

public sealed class GetAdminSessionsQueryHandler(IGameSessionRepository repository)
    : IRequestHandler<GetAdminSessionsQuery, OffsetPage<GameSessionDto>>
{
    public async Task<OffsetPage<GameSessionDto>> Handle(GetAdminSessionsQuery query, CancellationToken ct)
    {
        var sessions = await repository.GetRegistryPageAsync(query.Page, query.Status, query.GameType, ct);

        // Moderation view (platform.admin only): the raw server state, by design — an admin is not a
        // player, so the per-player projection does not apply here.
        return sessions.Map(GameSessionDto.FromEntity);
    }
}
