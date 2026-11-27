using System.Text.Json.Serialization;

namespace TurnBasedGame.GameService.Domain.Games;

// Wire contract for the Battleship processor. Hidden-state game with a setup phase: the view is
// per-player and the opponent's un-hit ships are never part of it (anti-cheat boundary). A setup and a
// shot are read whole or refused: an unknown field or a missing coordinate fails them.

/// <summary>Creation config: board size (10..20).</summary>
public sealed record BattleshipConfig(int BoardSize);

/// <summary>Setup payload: the fleet; each ship is a straight, contiguous line of grid cells.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BattleshipSetup(IReadOnlyList<IReadOnlyList<CellCoord>> Ships);

/// <summary>Move payload: the cell to shoot on the opponent's board.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BattleshipShot([property: JsonRequired] int Row, [property: JsonRequired] int Col);

/// <summary>
/// Per-player view. <see cref="You"/> is my own board (my ships + shots I have received, fully
/// visible). <see cref="Opponent"/> shows ONLY the shots I have fired at them (hit/miss); their
/// un-hit ship cells are never present.
/// </summary>
public sealed record BattleshipView(
    int Size,
    bool SetupComplete,
    BattleshipOwnBoard? You,
    BattleshipOpponentBoard? Opponent);

/// <summary>My own board: my fleet and the shots the opponent has fired at me.</summary>
public sealed record BattleshipOwnBoard(
    IReadOnlyList<IReadOnlyList<CellCoord>> Ships,
    IReadOnlyList<CellCoord> ShotsReceived);

/// <summary>The opponent's board as I may see it: only the shots I have fired, each with its result.</summary>
public sealed record BattleshipOpponentBoard(IReadOnlyList<BattleshipShotResult> Shots);

/// <summary>A shot I fired at the opponent and whether it hit.</summary>
public sealed record BattleshipShotResult(int Row, int Col, bool Hit);

/// <summary>The codes Battleship refuses with — part of its contract: the client shows each by its code.</summary>
public static class BattleshipErrors
{
    public const string PlayerCount = "Battleship.PlayerCount";
    public const string InvalidConfig = "Battleship.InvalidConfig";
    public const string InvalidSetup = "Battleship.InvalidSetup";
    public const string InvalidShip = "Battleship.InvalidShip";
    public const string OutOfBounds = "Battleship.OutOfBounds";
    public const string Overlap = "Battleship.Overlap";
    public const string Touching = "Battleship.Touching";
    public const string WrongFleet = "Battleship.WrongFleet";
    public const string InvalidAction = "Battleship.InvalidAction";
    public const string NotReady = "Battleship.NotReady";
    public const string InvalidMove = "Battleship.InvalidMove";
    public const string AlreadyShot = "Battleship.AlreadyShot";
}

/// <summary>How a Battleship game ends (<see cref="GameOutcome.Reason"/>; a player's early end is <see cref="GameEndReasons.Finished"/>).</summary>
public static class BattleshipEndReasons
{
    /// <summary>The opponent's whole fleet is sunk.</summary>
    public const string AllShipsSunk = "AllShipsSunk";
}
