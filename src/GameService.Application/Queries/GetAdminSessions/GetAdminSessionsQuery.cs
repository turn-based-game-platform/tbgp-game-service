using MediatR;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.GameService.Application.Dto;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Application.Queries.GetAdminSessions;

/// <summary>A page of the admin registry: every session, of <see cref="Status"/> and <see cref="GameType"/> when they are given.</summary>
public sealed record GetAdminSessionsQuery(OffsetPageRequest Page, GameSessionStatus? Status = null, string? GameType = null)
    : IRequest<OffsetPage<GameSessionDto>>;
