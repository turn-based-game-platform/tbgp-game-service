using System.Text.Json.Serialization;

namespace TurnBasedGame.GameService.Domain.Games;

// Wire contract for the Tic-Tac-Toe processor: the exact shapes that cross the processor boundary
// (creation config in, move in, per-player view out). These are the single source of truth the
// front-end driver and the service tests build against. No hidden information in this game. A move
// is read whole or refused: an unknown field or a missing coordinate fails it.

/// <summary>The initiator's proposal: the board size (default 3). Seats (X / O) come from the session.</summary>
public sealed record TicTacToeProposal(int BoardSize);

/// <summary>Creation config: board size + which player is X (moves first) vs O.</summary>
public sealed record TicTacToeConfig(int BoardSize, Guid XPlayerId, Guid OPlayerId);

/// <summary>Move payload: the cell to mark.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TicTacToeMove([property: JsonRequired] int Row, [property: JsonRequired] int Col);

/// <summary>Per-player view (full board, no hidden info): row-major cells of "X" / "O" / null.</summary>
public sealed record TicTacToeView(int Size, IReadOnlyList<string?> Cells);
