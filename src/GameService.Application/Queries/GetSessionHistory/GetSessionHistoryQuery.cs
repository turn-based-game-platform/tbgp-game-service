using MediatR;
using TurnBasedGame.GameService.Application.Dto;

namespace TurnBasedGame.GameService.Application.Queries.GetSessionHistory;

public sealed record GetSessionHistoryQuery(Guid SessionId)
    : IRequest<(List<TurnHistoryDto> Turns, List<SessionStateHistoryDto> States)>;
