using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Application.Commands.ForceFinish;

/// <summary>
/// Admin force-finish with an explicit outcome: <see cref="GameEndKind.Aborted"/> (default — no result),
/// <see cref="GameEndKind.Draw"/>, or <see cref="GameEndKind.Decided"/> with the <paramref name="WinnerId"/>
/// the admin awards the win to.
/// </summary>
public sealed record ForceFinishCommand(
    Guid SessionId,
    Guid AdminId,
    GameEndKind EndKind = GameEndKind.Aborted,
    Guid? WinnerId = null)
    : IRequest<Result>, ICommand<Result>;
