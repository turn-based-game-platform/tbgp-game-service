using MediatR;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.GameService.Application.Dto;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Application.Queries.GetMySessions;

/// <summary>A page of a player's sessions, of <see cref="Status"/> and <see cref="GameType"/> when they are given.</summary>
public sealed record GetMySessionsQuery(Guid PlayerId, CursorPageRequest Page, GameSessionStatus? Status = null, string? GameType = null)
    : IRequest<CursorPage<GameSessionDto>>;
