using MediatR;
using Microsoft.Extensions.Logging;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Application.Caching;
using TurnBasedGame.GameService.Application.Logging;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Commands.Rollback;

public sealed class RollbackCommandHandler(
    IGameSessionRepository sessionRepo,
    IGameProcessorRegistry processorRegistry,
    ICacheEvictionCollector cacheEviction,
    TimeProvider clock,
    ILogger<RollbackCommandHandler> logger)
    : IRequestHandler<RollbackCommand, Result>
{
    public async Task<Result> Handle(RollbackCommand cmd, CancellationToken ct)
    {
        // The rollback restores the board recorded in the turn journal, so load the session with it.
        var session = await sessionRepo.GetByIdWithJournalAsync(cmd.SessionId, ct);
        if (session is null)
        {
            return DomainErrors.GameSession.NotFound(cmd.SessionId);
        }

        var processor = processorRegistry.Get(session.GameType);
        var result = session.RollbackTo(processor, cmd.TargetStepNumber, clock.GetUtcNow().UtcDateTime);
        if (result.IsSuccess)
        {
            cacheEviction.Evict(GameSessionCacheKeys.ById(cmd.SessionId));
            GameLog.GameRolledBack(logger, session.Id, cmd.TargetStepNumber);
        }

        return result;
    }
}
