using MediatR;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.GameService.Application.Dto;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Queries.GetMySessions;

public sealed class GetMySessionsQueryHandler(IGameSessionRepository repository, IGameProcessorRegistry processorRegistry)
    : IRequestHandler<GetMySessionsQuery, CursorPage<GameSessionDto>>
{
    public async Task<CursorPage<GameSessionDto>> Handle(GetMySessionsQuery query, CancellationToken ct)
    {
        var sessions = await repository.GetPageByParticipantAsync(query.PlayerId, query.Page, query.Status, query.GameType, ct);

        // A listing is a player-facing read too: each session carries the caller's own view, never the
        // raw state (which would expose e.g. the opponent's hidden fleet) — same rule as GET /sessions/{id}.
        return sessions.Map(s => GameSessionDto.FromEntity(s).ForPlayer(processorRegistry, query.PlayerId));
    }
}
