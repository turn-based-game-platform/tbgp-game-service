using MediatR;
using Platform.Shared.Kernel.Paging;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Application.Dto;

namespace TurnBasedGame.GameService.Application.Queries.GetSessionHistory;

/// <summary>A session's history: a page of its turns, and its status transitions; a session that is not there is not found.</summary>
public sealed record GetSessionHistoryQuery(Guid SessionId, CursorPageRequest Page) : IRequest<Result<SessionHistoryDto>>;
