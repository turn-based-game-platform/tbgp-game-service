using System.Text.Json;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// One participant's server-filtered view of the state after a turn, carried in
/// <see cref="Events.GameTurnMadeDomainEvent"/>. <see cref="View"/> is the processor's per-player
/// projection (<see cref="IGameProcessor.GetPlayerView"/>) as structured JSON — the anti-cheat boundary,
/// with hidden information already stripped. Powers the realtime per-player push: each participant
/// receives their own slice via Notification.
/// </summary>
public sealed record ParticipantView(Guid PlayerId, JsonElement View);
