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
        return sessions.Select(GameSessionDto.FromEntity).ToList();
    }
}
