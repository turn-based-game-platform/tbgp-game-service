using MediatR;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Application.Dto;

namespace TurnBasedGame.GameService.Application.Queries.GetSession;

/// <summary>A session in the requesting player's own view; one that is missing or not theirs is the session's not-found.</summary>
public sealed record GetSessionQuery(Guid SessionId, Guid RequestingPlayerId) : IRequest<Result<GameSessionDto>>;
