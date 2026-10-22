using MediatR;
using TurnBasedGame.GameService.Application.Dto;

namespace TurnBasedGame.GameService.Application.Queries.GetSession;

public sealed record GetSessionQuery(Guid SessionId, Guid RequestingPlayerId) : IRequest<GameSessionDto?>;
