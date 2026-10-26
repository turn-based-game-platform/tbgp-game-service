using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.GameService.Application.Commands.SubmitSetup;

/// <summary>Submits one player's setup (opaque game-specific JSON) during the Setup phase.</summary>
public sealed record SubmitSetupCommand(Guid SessionId, Guid PlayerId, string SetupJson)
    : IRequest<Result>, ICommand<Result>;
