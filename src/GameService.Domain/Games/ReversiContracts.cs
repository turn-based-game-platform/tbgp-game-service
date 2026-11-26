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

/// <summary>The codes Reversi refuses with — part of its contract: the client shows each by its code.</summary>
public static class ReversiErrors
{
    public const string PlayerCount = "Reversi.PlayerCount";
    public const string InvalidConfig = "Reversi.InvalidConfig";
    public const string NoSetup = "Reversi.NoSetup";
    public const string InvalidAction = "Reversi.InvalidAction";
    public const string InvalidMove = "Reversi.InvalidMove";
    public const string OutOfBounds = "Reversi.OutOfBounds";
    public const string IllegalMove = "Reversi.IllegalMove";
}

/// <summary>How a Reversi game ends (<see cref="GameOutcome.Reason"/>; a player's early end is <see cref="GameEndReasons.Finished"/>).</summary>
public static class ReversiEndReasons
{
    /// <summary>Neither can move and the discs are equal: a draw.</summary>
    public const string EqualDiscs = "EqualDiscs";

    /// <summary>Neither can move; the one with more discs wins.</summary>
    public const string MoreDiscs = "MoreDiscs";
}
