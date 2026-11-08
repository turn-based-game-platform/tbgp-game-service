using MediatR;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.GameService.Application.Dto;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Queries.GetSessionHistory;

public sealed class GetSessionHistoryQueryHandler(ITurnHistoryRepository repository)
    : IRequestHandler<GetSessionHistoryQuery, (CursorPage<TurnHistoryDto> Turns, List<SessionStateHistoryDto> States)>
{
    public async Task<(CursorPage<TurnHistoryDto> Turns, List<SessionStateHistoryDto> States)> Handle(
        GetSessionHistoryQuery query, CancellationToken ct)
    {
        var turns = await repository.GetPageBySessionIdAsync(query.SessionId, query.Page, ct);
        var states = await repository.GetStateHistoryBySessionIdAsync(query.SessionId, ct);

        return (turns.Map(TurnHistoryDto.FromEntity), states.Select(SessionStateHistoryDto.FromEntity).ToList());
    }
}
