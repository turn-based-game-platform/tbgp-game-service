using System.Text.Json;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Result of applying one player's setup. <see cref="NewBoardState"/> is the processor's updated opaque
/// state (structured JSON, now including this player's setup); <see cref="AllReady"/> is true when every
/// participant has submitted a valid setup, which tells the orchestrator it may start the game.
/// </summary>
public sealed record SetupResult(JsonElement NewBoardState, bool AllReady);
