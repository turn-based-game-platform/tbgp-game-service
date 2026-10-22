using MediatR;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Application.Caching;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Commands.MakeTurn;

public sealed class MakeTurnCommandHandler(
    IGameSessionRepository sessionRepo,
    IGameProcessorRegistry processorRegistry,
    ICacheEvictionCollector cacheEviction)
    : IRequestHandler<MakeTurnCommand, Result>
{
    public async Task<Result> Handle(MakeTurnCommand cmd, CancellationToken ct)
    {
        var session = await sessionRepo.GetByIdAsync(cmd.SessionId, ct);
        if (session is null)
        {
            return DomainErrors.GameSession.NotFound(cmd.SessionId);
        }

        if (!session.HasParticipant(cmd.PlayerId))
        {
            return DomainErrors.GameSession.NotParticipant(cmd.SessionId, cmd.PlayerId);
        }

        var processor = processorRegistry.Get(session.GameType);
        var result = session.MakeTurn(processor, cmd.PlayerId, cmd.Action);
        if (result.IsSuccess)
        {
            cacheEviction.Evict(GameSessionCacheKeys.ById(cmd.SessionId));
        }

        return result;
    }
}
