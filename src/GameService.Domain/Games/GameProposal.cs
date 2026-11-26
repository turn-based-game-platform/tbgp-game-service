using System.Text.Json;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Shared helpers for <see cref="IGameProcessor.CreateConfig"/>: reading the initiator's proposal into a
/// game's own proposal type, and checking the seat count a game supports.
/// </summary>
internal static class GameProposal
{
    /// <summary>
    /// Reads the initiator's proposal; an empty one yields null, i.e. the game's defaults (fields the game does not
    /// know — such as the <c>gameType</c> selector — are ignored). Options that cannot be read are refused with the
    /// game's <paramref name="invalidCode"/>, never replaced by the defaults.
    /// </summary>
    public static T? Read<T>(JsonElement proposedConfig, JsonSerializerOptions jsonOptions, string invalidCode) where T : class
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
            throw GameRefusal.Illegal(invalidCode, "The game's options cannot be read.");
        }
    }

    /// <summary>Refuses, with the game's own <paramref name="code"/>, a seat count the game cannot be played with.</summary>
    public static void RequirePlayers(IReadOnlyList<Guid> participantIds, int count, string code)
    {
        if (participantIds.Count != count)
        {
            throw GameRefusal.Illegal(code, $"This game needs exactly {count} players.",
                new Dictionary<string, object> { ["expected"] = count, ["actual"] = participantIds.Count });
        }
    }
}
