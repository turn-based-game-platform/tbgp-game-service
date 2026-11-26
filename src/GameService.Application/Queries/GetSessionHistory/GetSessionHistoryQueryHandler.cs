using MediatR;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Application.Dto;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Queries.GetSessionHistory;

public sealed class GetSessionHistoryQueryHandler(IGameSessionRepository sessions, ITurnHistoryRepository repository)
    : IRequestHandler<GetSessionHistoryQuery, Result<SessionHistoryDto>>
{
    public async Task<Result<SessionHistoryDto>> Handle(GetSessionHistoryQuery query, CancellationToken ct)
    {
        // A session that is not there has no history to show: the admin is told so, not given an empty one.
        if (await sessions.GetByIdAsync(query.SessionId, ct) is null)
        {
            return DomainErrors.GameSession.NotFound(query.SessionId);
        }

        var turns = await repository.GetPageBySessionIdAsync(query.SessionId, query.Page, ct);
        var states = await repository.GetStateHistoryBySessionIdAsync(query.SessionId, ct);

        return new SessionHistoryDto(turns.Map(TurnHistoryDto.FromEntity), states.Select(SessionStateHistoryDto.FromEntity).ToList());
    }
}
