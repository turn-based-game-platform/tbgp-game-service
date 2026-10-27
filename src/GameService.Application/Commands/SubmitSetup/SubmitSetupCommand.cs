using System.Text.Json;
using MediatR;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.GameService.Application.Commands.SubmitSetup;

/// <summary>
/// Submits one player's setup during the Setup phase — the game's setup contract (e.g. the Battleship
/// fleet) as structured JSON. An absent setup (<see cref="JsonValueKind.Undefined"/>) is rejected by the
/// processor with its own typed error.
/// </summary>
public sealed record SubmitSetupCommand(Guid SessionId, Guid PlayerId, JsonElement Setup)
    : IRequest<Result>, ICommand<Result>;
