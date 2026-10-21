using MediatR;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Application.Caching;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Commands.Rollback;

public sealed class RollbackCommandHandler(
    IGameSessionRepository sessionRepo,
    ICacheEvictionCollector cacheEviction)
    : IRequestHandler<RollbackCommand, Result>
{
    public async Task<Result> Handle(RollbackCommand cmd, CancellationToken ct)
    {
        var session = await sessionRepo.GetByIdAsync(cmd.SessionId, ct);
        if (session is null)
        {
            return DomainErrors.GameSession.NotFound(cmd.SessionId);
        }

        var result = session.RollbackTo(cmd.TargetStepNumber);
        if (result.IsSuccess)
        {
            cacheEviction.Evict(GameSessionCacheKeys.ById(cmd.SessionId));
        }

        return result;
    }
}
