using MediatR;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.GameService.Application.Dto;

namespace TurnBasedGame.GameService.Application.Queries.GetSessionHistory;

/// <summary>A session's history: a page of its turns, and its status transitions (few, and bounded).</summary>
public sealed record GetSessionHistoryQuery(Guid SessionId, CursorPageRequest Page)
    : IRequest<(CursorPage<TurnHistoryDto> Turns, List<SessionStateHistoryDto> States)>;
