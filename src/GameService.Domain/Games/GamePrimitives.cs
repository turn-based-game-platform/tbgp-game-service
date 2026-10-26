using System.Text.Json;
using System.Text.Json.Serialization;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// A zero-based coordinate of a single cell in a 2D grid board (row, column). Shared PRIMITIVE of
/// cell-based 2D games (Tic-Tac-Toe, Battleship, Reversi) — the building block their wire contracts
/// are made of, not a game contract itself. Games on a different topology (hexagonal, FEN-style chess,
/// card games, ...) do not use it and declare their own coordinate type. Each concrete game owns its
/// own Config / Setup / Move / View contract (see the per-game *Contracts.cs files).
/// </summary>
public readonly record struct CellCoord(int Row, int Col);

/// <summary>
/// The single JSON policy for all game wire contracts: camelCase property names (so the generated
/// front-end types read naturally), case-insensitive on read (tolerant of hand-written payloads), and
/// nulls omitted. Internal opaque board state is (de)serialized with the same policy so it round-trips.
/// </summary>
internal static class GameJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}
