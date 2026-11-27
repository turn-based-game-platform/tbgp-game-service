using System.Text.Json.Serialization;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// A zero-based coordinate of a single cell in a 2D grid board (row, column). Shared PRIMITIVE of
/// cell-based 2D games (Tic-Tac-Toe, Battleship, Reversi) — the building block their wire contracts
/// are made of, not a game contract itself. Games on a different topology (hexagonal, FEN-style chess,
/// card games, ...) do not use it and declare their own coordinate type. Each concrete game owns its
/// own Config / Setup / Move / View contract (see the per-game *Contracts.cs files). Read whole or
/// refused: an unknown field or a missing coordinate fails it, so a missing one never reads as zero.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public readonly record struct CellCoord([property: JsonRequired] int Row, [property: JsonRequired] int Col);
