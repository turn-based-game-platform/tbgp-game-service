using System.Text.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace TurnBasedGame.GameService.Infrastructure.Data.Configurations;

/// <summary>
/// Maps a domain <see cref="JsonElement"/> onto a <c>jsonb</c> column. The domain works with structured
/// JSON end to end; text exists only here, at the storage edge. Values are compared by their JSON text,
/// so reassigning a board marks the row modified, and snapshots are detached clones.
/// </summary>
internal static class JsonElementConversion
{
    public static readonly ValueConverter<JsonElement, string> Converter = new(
        value => value.GetRawText(),
        text => Parse(text));

    public static readonly ValueComparer<JsonElement> Comparer = new(
        (left, right) => left.GetRawText() == right.GetRawText(),
        value => value.GetRawText().GetHashCode(),
        value => value.Clone());

    public static readonly ValueConverter<JsonElement?, string?> NullableConverter = new(
        value => value.HasValue ? value.Value.GetRawText() : null,
        text => text == null ? (JsonElement?)null : Parse(text));

    public static readonly ValueComparer<JsonElement?> NullableComparer = new(
        (left, right) => (left.HasValue ? left.Value.GetRawText() : null) == (right.HasValue ? right.Value.GetRawText() : null),
        value => value.HasValue ? value.Value.GetRawText().GetHashCode() : 0,
        value => value.HasValue ? (JsonElement?)value.Value.Clone() : null);

    private static JsonElement Parse(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }
}
