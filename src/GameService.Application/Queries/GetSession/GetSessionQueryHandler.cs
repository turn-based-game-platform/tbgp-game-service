using MediatR;
using TurnBasedGame.GameService.Application.Dto;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Queries.GetSession;

public sealed class GetSessionQueryHandler(IGameSessionRepository repository)
    : IRequestHandler<GetSessionQuery, GameSessionDto?>
{
    public async Task<GameSessionDto?> Handle(GetSessionQuery query, CancellationToken ct)
    {
        var session = await repository.GetByIdAsync(query.SessionId, ct);

        // Not found, or the caller is not a participant → treat as not found (404) so the
        // endpoint does not leak the existence of other players' sessions (spec §2.3).
        if (session is null || !session.HasParticipant(query.RequestingPlayerId))
        {
            return null;
        }

        return GameSessionDto.FromEntity(session);
    }
}
