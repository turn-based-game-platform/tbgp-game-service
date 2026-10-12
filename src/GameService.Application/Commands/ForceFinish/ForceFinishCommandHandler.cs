using MediatR;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Commands.ForceFinish;

public sealed class ForceFinishCommandHandler(IGameSessionRepository sessionRepo)
    : IRequestHandler<ForceFinishCommand, Result>
{
    public async Task<Result> Handle(ForceFinishCommand cmd, CancellationToken ct)
    {
        var session = await sessionRepo.GetByIdAsync(cmd.SessionId, ct);
        if (session is null)
            return DomainErrors.GameSession.NotFound(cmd.SessionId);

        return session.ForceFinish(cmd.AdminId);
    }
}