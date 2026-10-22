using MediatR;
using TurnBasedGame.GameService.Application.Dto;

namespace TurnBasedGame.GameService.Application.Queries.GetMySessions;

public sealed record GetMySessionsQuery(Guid PlayerId) : IRequest<List<GameSessionDto>>;
