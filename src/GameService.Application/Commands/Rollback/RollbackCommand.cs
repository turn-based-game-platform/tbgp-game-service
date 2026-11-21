using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.GameService.Application.Commands.Rollback;

public sealed record RollbackCommand(Guid SessionId, int TargetStepNumber)
    : IRequest<Result>, ICommand<Result>;
