using MediatR;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Application.Caching;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Commands.SubmitSetup;

public sealed class SubmitSetupCommandHandler(
    IGameSessionRepository sessionRepo,
    IGameProcessorRegistry processorRegistry,
    ICacheEvictionCollector cacheEviction)
    : IRequestHandler<SubmitSetupCommand, Result>
{
    public async Task<Result> Handle(SubmitSetupCommand cmd, CancellationToken ct)
    {
        var session = await sessionRepo.GetByIdAsync(cmd.SessionId, ct);
        if (session is null)
        {
            return DomainErrors.GameSession.NotFound(cmd.SessionId);
        }

        var processor = processorRegistry.Get(session.GameType);
        var result = session.SubmitSetup(processor, cmd.PlayerId, cmd.SetupJson);
        if (result.IsSuccess)
        {
            cacheEviction.Evict(GameSessionCacheKeys.ById(cmd.SessionId));
        }

        return result;
    }
}
