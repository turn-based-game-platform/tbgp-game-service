using MediatR;
using Microsoft.Extensions.Logging;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Application.Caching;
using TurnBasedGame.GameService.Application.Logging;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Commands.SubmitSetup;

public sealed class SubmitSetupCommandHandler(
    IGameSessionRepository sessionRepo,
    IGameProcessorRegistry processorRegistry,
    ICacheEvictionCollector cacheEviction,
    TimeProvider clock,
    ILogger<SubmitSetupCommandHandler> logger)
    : IRequestHandler<SubmitSetupCommand, Result>
{
    public async Task<Result> Handle(SubmitSetupCommand cmd, CancellationToken ct)
    {
        // A session that is not the caller's is answered as a missing one: the answer never tells that it exists.
        var session = await sessionRepo.GetByIdAsync(cmd.SessionId, ct);
        if (session is null || !session.HasParticipant(cmd.PlayerId))
        {
            return DomainErrors.GameSession.NotFound(cmd.SessionId);
        }

        var processor = processorRegistry.Get(session.GameType);
        var result = session.SubmitSetup(processor, cmd.PlayerId, cmd.Setup, clock.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            cacheEviction.Evict(GameSessionCacheKeys.ById(cmd.SessionId));

            // The last player's setup is what starts the game.
            if (session.Status == GameSessionStatus.InProgress)
            {
                GameLog.GameStarted(logger, session.Id, session.GameType);
            }
        }

        return result;
    }
}
