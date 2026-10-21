using MediatR;
using TurnBasedGame.GameService.Application.Dto;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Queries.GetSessionHistory;

public sealed class GetSessionHistoryQueryHandler(ITurnHistoryRepository repository)
    : IRequestHandler<GetSessionHistoryQuery, (List<TurnHistoryDto> Turns, List<SessionStateHistoryDto> States)>
{
    public async Task<(List<TurnHistoryDto> Turns, List<SessionStateHistoryDto> States)> Handle(
        GetSessionHistoryQuery query, CancellationToken ct)
    {
        var turns = await repository.GetBySessionIdAsync(query.SessionId, ct);
        var states = await repository.GetStateHistoryBySessionIdAsync(query.SessionId, ct);

        return (
            turns.Select(TurnHistoryDto.FromEntity).ToList(),
            states.Select(SessionStateHistoryDto.FromEntity).ToList());
    }
}
