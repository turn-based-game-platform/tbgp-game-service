using MediatR;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Commands.Rollback;

public sealed class RollbackCommandHandler(IGameSessionRepository sessionRepo)
    : IRequestHandler<RollbackCommand, Result>
{
    public async Task<Result> Handle(RollbackCommand cmd, CancellationToken ct)
    {
        var session = await sessionRepo.GetByIdAsync(cmd.SessionId, ct);
        if (session is null)
            return DomainErrors.GameSession.NotFound(cmd.SessionId);

        return session.RollbackTo(cmd.TargetStepNumber);
    }
}