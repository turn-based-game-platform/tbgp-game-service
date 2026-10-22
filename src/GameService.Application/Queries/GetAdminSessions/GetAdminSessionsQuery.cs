using MediatR;
using TurnBasedGame.GameService.Application.Dto;

namespace TurnBasedGame.GameService.Application.Queries.GetAdminSessions;

public sealed record GetAdminSessionsQuery : IRequest<List<GameSessionDto>>;
