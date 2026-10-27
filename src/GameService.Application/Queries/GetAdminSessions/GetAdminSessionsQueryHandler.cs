using MediatR;
using TurnBasedGame.GameService.Application.Dto;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Queries.GetAdminSessions;

public sealed class GetAdminSessionsQueryHandler(IGameSessionRepository repository)
    : IRequestHandler<GetAdminSessionsQuery, List<GameSessionDto>>
{
    public async Task<List<GameSessionDto>> Handle(GetAdminSessionsQuery query, CancellationToken ct)
    {
        var sessions = await repository.GetActiveAsync(ct);

        // Moderation view (platform.admin only): the raw server state, by design — an admin is not a
        // player, so the per-player projection does not apply here.
        return sessions.Select(GameSessionDto.FromEntity).ToList();
    }
}
