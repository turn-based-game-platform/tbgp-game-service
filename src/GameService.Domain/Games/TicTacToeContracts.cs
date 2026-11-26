using System.Text.Json.Serialization;

namespace TurnBasedGame.GameService.Domain.Games;

// Wire contract for the Tic-Tac-Toe processor: the exact shapes that cross the processor boundary
// (creation config in, move in, per-player view out). These are the single source of truth the
// front-end driver and the service tests build against. No hidden information in this game. A move
// is read whole or refused: an unknown field or a missing coordinate fails it.

/// <summary>The initiator's proposal: the board size (3..10, default 3). Seats (X / O) come from the session.</summary>
public sealed record TicTacToeProposal(int BoardSize);

/// <summary>Creation config: board size + which player is X (moves first) vs O.</summary>
public sealed record TicTacToeConfig(int BoardSize, Guid XPlayerId, Guid OPlayerId);

/// <summary>Move payload: the cell to mark.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TicTacToeMove([property: JsonRequired] int Row, [property: JsonRequired] int Col);

/// <summary>Per-player view (full board, no hidden info): row-major cells of "X" / "O" / null.</summary>
public sealed record TicTacToeView(int Size, IReadOnlyList<string?> Cells);

/// <summary>The codes Tic-Tac-Toe refuses with — part of its contract: the client shows each by its code.</summary>
public static class TicTacToeErrors
{
    public const string PlayerCount = "TicTacToe.PlayerCount";
    public const string InvalidConfig = "TicTacToe.InvalidConfig";
    public const string MissingConfig = "TicTacToe.MissingConfig";
    public const string NoSetup = "TicTacToe.NoSetup";
    public const string InvalidAction = "TicTacToe.InvalidAction";
    public const string InvalidMove = "TicTacToe.InvalidMove";
    public const string OutOfBounds = "TicTacToe.OutOfBounds";
    public const string CellOccupied = "TicTacToe.CellOccupied";
}

/// <summary>How a Tic-Tac-Toe game ends (<see cref="GameOutcome.Reason"/>; a player's early end is <see cref="GameEndReasons.Finished"/>).</summary>
public static class TicTacToeEndReasons
{
    /// <summary>A full line of one mark — a row, a column or a diagonal.</summary>
    public const string ThreeInARow = "ThreeInARow";

    /// <summary>The board is full with no line: a draw.</summary>
    public const string BoardFull = "BoardFull";
}
