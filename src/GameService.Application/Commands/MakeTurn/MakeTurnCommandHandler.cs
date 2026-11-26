using MediatR;
using Microsoft.Extensions.Logging;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Application.Caching;
using TurnBasedGame.GameService.Application.Logging;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Commands.MakeTurn;

public sealed class MakeTurnCommandHandler(
    IGameSessionRepository sessionRepo,
    IGameProcessorRegistry processorRegistry,
    ICacheEvictionCollector cacheEviction,
    TimeProvider clock,
    ILogger<MakeTurnCommandHandler> logger)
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
        var result = session.MakeTurn(processor, cmd.PlayerId, cmd.Action, clock.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            cacheEviction.Evict(GameSessionCacheKeys.ById(cmd.SessionId));
            if (session.EndKind is { } endKind)
            {
                GameLog.GameEnded(logger, session.Id, session.GameType, endKind);
            }
        }

        return result;
    }
}
