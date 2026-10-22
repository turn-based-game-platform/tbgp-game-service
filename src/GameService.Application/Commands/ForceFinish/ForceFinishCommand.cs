using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.GameService.Application.Commands.ForceFinish;

public sealed record ForceFinishCommand(Guid SessionId, Guid AdminId)
    : IRequest<Result>, ICommand<Result>;
