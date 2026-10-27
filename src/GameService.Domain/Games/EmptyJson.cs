using System.Text.Json;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// The empty JSON object — the initial board and config of a session — and the check processors use to
/// tell "nothing yet" from real state. The shared instance is detached (cloned), so it is safe to keep.
/// </summary>
public static class EmptyJson
{
    public static JsonElement Object { get; } = Parse("{}");

    /// <summary>True for an absent value (undefined / null) or an object with no properties.</summary>
    public static bool IsEmptyJson(this JsonElement value) =>
        value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
        || (value.ValueKind == JsonValueKind.Object && !value.EnumerateObject().Any());

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
