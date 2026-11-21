using System.Text.Json;
using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Shared helpers for <see cref="IGameProcessor.CreateConfig"/>: reading the initiator's proposal into a
/// game's own proposal type, and checking the seat count a game supports.
/// </summary>
internal static class GameProposal
{
    /// <summary>
    /// Reads the initiator's proposal; an empty or malformed proposal yields null, i.e. the game's defaults
    /// (fields the game does not know — such as the <c>gameType</c> selector — are ignored).
    /// </summary>
    public static T? Read<T>(JsonElement proposedConfig, JsonSerializerOptions jsonOptions) where T : class
    {
        if (proposedConfig.ValueKind != JsonValueKind.Object || proposedConfig.IsEmptyJson())
        {
            return null;
        }

        try
        {
            return proposedConfig.Deserialize<T>(jsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Throws when the game is offered a seat count it cannot be played with.</summary>
    public static void RequirePlayers(IReadOnlyList<Guid> participantIds, int count, string gamePrefix)
    {
        if (participantIds.Count != count)
        {
            throw new DomainException($"{gamePrefix}.PlayerCount", $"This game needs exactly {count} players.",
                new Dictionary<string, object> { ["expected"] = count, ["actual"] = participantIds.Count });
        }
    }
}
