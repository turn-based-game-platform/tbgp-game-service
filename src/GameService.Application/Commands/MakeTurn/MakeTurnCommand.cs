using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Application.Commands.MakeTurn;

public sealed record MakeTurnCommand(Guid SessionId, Guid PlayerId, TurnAction Action)
    : IRequest<Result>, ICommand<Result>;
