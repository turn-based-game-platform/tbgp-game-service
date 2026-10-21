using MediatR;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Application.Caching;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Commands.ForceFinish;

public sealed class ForceFinishCommandHandler(
    IGameSessionRepository sessionRepo,
    ICacheEvictionCollector cacheEviction)
    : IRequestHandler<ForceFinishCommand, Result>
{
    public async Task<Result> Handle(ForceFinishCommand cmd, CancellationToken ct)
    {
        var session = await sessionRepo.GetByIdAsync(cmd.SessionId, ct);
        if (session is null)
        {
            return DomainErrors.GameSession.NotFound(cmd.SessionId);
        }

        var result = session.ForceFinish(cmd.AdminId);
        if (result.IsSuccess)
        {
            cacheEviction.Evict(GameSessionCacheKeys.ById(cmd.SessionId));
        }

        return result;
    }
}
