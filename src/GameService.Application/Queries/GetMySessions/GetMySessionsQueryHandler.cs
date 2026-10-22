using MediatR;
using TurnBasedGame.GameService.Application.Dto;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Queries.GetMySessions;

public sealed class GetMySessionsQueryHandler(IGameSessionRepository repository)
    : IRequestHandler<GetMySessionsQuery, List<GameSessionDto>>
{
    public async Task<List<GameSessionDto>> Handle(GetMySessionsQuery query, CancellationToken ct)
    {
        var sessions = await repository.GetByParticipantIdAsync(query.PlayerId, ct);
        return sessions.Select(GameSessionDto.FromEntity).ToList();
    }
}
