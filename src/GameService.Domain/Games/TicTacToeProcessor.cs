using System.Text.Json;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Tic-Tac-Toe processor. Board size is chosen at session start (config). The first
/// participant (X) moves first; the second (O) follows. Board state is a JSON blob
/// holding the grid and whose turn it is.
/// </summary>
public sealed class TicTacToeProcessor : IGameProcessor
{
    public const string GameTypeKey = "tictactoe";

    public string GameType => GameTypeKey;

    public TurnResult ApplyTurn(GameState state, TurnAction action, Guid playerId)
    {
        if (action.Type == TurnAction.Finish.Type)
        {
            // A player ending the game early, with no three-in-a-row, = abandon (no result).
            return new TurnResult(playerId, IsFinished: true, NewBoardState: state.BoardState,
                Outcome: GameOutcome.Aborted(state.ParticipantIds, "Finished"));
        }

        if (action.Type != "Move")
        {
            throw new DomainException("TicTacToe.InvalidAction", $"Action '{action.Type}' is not supported.");
        }

        var config = TicTacToeConfig.FromJson(state.ConfigJson);
        var board = TicTacToeBoard.FromJson(state.BoardState, config.BoardSize);

        var move = ParseMove(action.Payload);
        var mark = playerId == config.XPlayerId ? "X" : "O";

        if (board.Get(move.Row, move.Col) is not null)
        {
            throw new DomainException("TicTacToe.CellOccupied", $"Cell ({move.Row},{move.Col}) is already occupied.");
        }

        board.Set(move.Row, move.Col, mark);

        var winner = board.GetWinner();
        if (winner is not null)
        {
            var winnerId = winner == "X" ? config.XPlayerId : config.OPlayerId;
            var losers = state.ParticipantIds.Where(p => p != winnerId);
            return new TurnResult(winnerId, IsFinished: true, NewBoardState: board.ToJson(),
                Outcome: GameOutcome.SingleWinner(winnerId, losers, "ThreeInARow"));
        }

        if (board.IsFull())
        {
            return new TurnResult(playerId, IsFinished: true, NewBoardState: board.ToJson(),
                Outcome: GameOutcome.Draw(state.ParticipantIds, "BoardFull"));
        }

        var next = playerId == config.XPlayerId ? config.OPlayerId : config.XPlayerId;
        return new TurnResult(next, IsFinished: false, NewBoardState: board.ToJson());
    }

    private static (int Row, int Col) ParseMove(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new DomainException("TicTacToe.InvalidMove", "Move payload is required.");
        }

        try
        {
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;
            var row = root.GetProperty("row").GetInt32();
            var col = root.GetProperty("col").GetInt32();
            return (row, col);
        }
        catch (Exception)
        {
            throw new DomainException("TicTacToe.InvalidMove", "Move payload must be JSON with 'row' and 'col'.");
        }
    }
}

/// <summary>Game config: board size + which player is X (moves first) vs O.</summary>
public sealed record TicTacToeConfig(int BoardSize, Guid XPlayerId, Guid OPlayerId)
{
    public static TicTacToeConfig FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "{}")
        {
            throw new DomainException("TicTacToe.MissingConfig", "Tic-Tac-Toe requires boardSize, xPlayerId and oPlayerId.");
        }

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var size = root.GetProperty("boardSize").GetInt32();
        var x = root.GetProperty("xPlayerId").GetGuid();
        var o = root.GetProperty("oPlayerId").GetGuid();
        return new TicTacToeConfig(size, x, o);
    }
}

/// <summary>Board state: grid of marks (null = empty).</summary>
public sealed class TicTacToeBoard
{
    private readonly string?[,] _grid;

    private TicTacToeBoard(int size) => _grid = new string?[size, size];

    public static TicTacToeBoard FromJson(string json, int size)
    {
        var board = new TicTacToeBoard(size);
        if (string.IsNullOrWhiteSpace(json) || json == "{}")
        {
            return board;
        }

        using var doc = JsonDocument.Parse(json);
        var cells = doc.RootElement.GetProperty("cells");
        var i = 0;
        foreach (var cell in cells.EnumerateArray())
        {
            var row = i / size;
            var col = i % size;
            var value = cell.ValueKind == JsonValueKind.Null ? null : cell.GetString();
            board._grid[row, col] = value;
            i++;
        }
        return board;
    }

    public string? Get(int row, int col) => _grid[row, col];

    public void Set(int row, int col, string mark) => _grid[row, col] = mark;

    public bool IsFull()
    {
        foreach (var cell in _grid)
        {
            if (cell is null)
            {
                return false;
            }
        }

        return true;
    }

    public string? GetWinner()
    {
        var size = _grid.GetLength(0);

        // Rows and columns.
        for (var i = 0; i < size; i++)
        {
            if (LineWins(i, 0, 0, 1))
            {
                return _grid[i, 0];
            }

            if (LineWins(0, i, 1, 0))
            {
                return _grid[0, i];
            }
        }

        // Diagonals.
        if (LineWins(0, 0, 1, 1))
        {
            return _grid[0, 0];
        }

        if (LineWins(0, size - 1, 1, -1))
        {
            return _grid[0, size - 1];
        }

        return null;
    }

    private bool LineWins(int startRow, int startCol, int dRow, int dCol)
    {
        var size = _grid.GetLength(0);
        var first = _grid[startRow, startCol];
        if (first is null)
        {
            return false;
        }

        for (var i = 1; i < size; i++)
        {
            if (_grid[startRow + i * dRow, startCol + i * dCol] != first)
            {
                return false;
            }
        }
        return true;
    }

    public string ToJson()
    {
        var size = _grid.GetLength(0);
        var cells = new string?[size * size];
        for (var row = 0; row < size; row++)
        {
            for (var col = 0; col < size; col++)
            {
                cells[row * size + col] = _grid[row, col];
            }
        }

        return JsonSerializer.Serialize(new { cells });
    }
}
