using System.Text.Json.Serialization;

namespace TurnBasedGame.GameService.Domain.Games;

// Wire contract for the Reversi processor. Perfect-information game: the view is the full board. A move
// is read whole or refused: an unknown field or a missing coordinate fails it.

/// <summary>Creation config: board size (even, 4..16, default 8).</summary>
public sealed record ReversiConfig(int BoardSize);

/// <summary>Move payload: the cell to place a disc on.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReversiMove([property: JsonRequired] int Row, [property: JsonRequired] int Col);

/// <summary>Per-player view (full board, no hidden info): row-major cells of "B" / "W" / null.</summary>
public sealed record ReversiView(int Size, IReadOnlyList<string?> Cells);
