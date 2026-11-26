using MediatR;
using Microsoft.Extensions.Logging;
using Platform.Shared.Caching;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Application.Caching;
using TurnBasedGame.GameService.Application.Logging;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Commands.ForceFinish;

public sealed class ForceFinishCommandHandler(
    IGameSessionRepository sessionRepo,
    ICacheEvictionCollector cacheEviction,
    TimeProvider clock,
    ILogger<ForceFinishCommandHandler> logger)
    : IRequestHandler<ForceFinishCommand, Result>
{
    public async Task<Result> Handle(ForceFinishCommand cmd, CancellationToken ct)
    {
        var session = await sessionRepo.GetByIdAsync(cmd.SessionId, ct);
        if (session is null)
        {
            return DomainErrors.GameSession.NotFound(cmd.SessionId);
        }

        var players = session.Participants.Select(p => p.PlayerId).ToList();
        var outcome = cmd.EndKind switch
        {
            GameEndKind.Draw => GameOutcome.Draw(players, AdminEndReasons.Draw),
            // An awarded player who is not seated makes the outcome name a stranger — the aggregate rejects it.
            GameEndKind.Decided => GameOutcome.SingleWinner(
                cmd.WinnerId!.Value, players.Where(p => p != cmd.WinnerId), AdminEndReasons.Award),
            _ => null // Aborted: the aggregate records its default no-result outcome.
        };

        var result = session.ForceFinish(cmd.AdminId, clock.GetUtcNow().UtcDateTime, outcome);
        if (result.IsSuccess)
        {
            cacheEviction.Evict(GameSessionCacheKeys.ById(cmd.SessionId));
            GameLog.GameForceFinished(logger, session.Id, cmd.EndKind);
        }

        return result;
    }
}
