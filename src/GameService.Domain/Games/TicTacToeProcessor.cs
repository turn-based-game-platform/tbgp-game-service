using System.Text.Json;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Tic-Tac-Toe processor. Board size is chosen at session start (config). The first
/// participant (X) moves first; the second (O) follows. Board state is a JSON blob
/// holding the grid and whose turn it is. Its wire contract lives in <c>TicTacToeContracts.cs</c>.
/// </summary>
public sealed class TicTacToeProcessor : IGameProcessor
{
    public const string GameTypeKey = "tictactoe";

    public string GameType => GameTypeKey;

    public bool RequiresSetup => false;

    public SetupResult ApplySetup(GameState state, string setupJson, Guid playerId)
        => throw new DomainException("TicTacToe.NoSetup", "Tic-Tac-Toe has no setup phase; board size is creation config.");

    // No hidden information: every player sees the full board, projected into the view contract.
    public string GetPlayerView(GameState state, Guid targetPlayerId)
    {
        var config = ParseConfig(state.ConfigJson);
        var board = TicTacToeBoard.FromJson(state.BoardState, config.BoardSize);
        return JsonSerializer.Serialize(board.ToView(config.BoardSize), GameJson.Options);
    }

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

        var config = ParseConfig(state.ConfigJson);
        var board = TicTacToeBoard.FromJson(state.BoardState, config.BoardSize);

        var move = ParseMove(action.Payload);
        var mark = playerId == config.XPlayerId ? "X" : "O";

        if (board.Get(move.Row, move.Col) is not null)
        {
            throw new DomainException("TicTacToe.CellOccupied", $"Cell ({move.Row},{move.Col}) is already occupied.",
                new Dictionary<string, object> { ["row"] = move.Row, ["col"] = move.Col });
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

    private static TicTacToeConfig ParseConfig(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "{}")
        {
            throw new DomainException("TicTacToe.MissingConfig", "Tic-Tac-Toe requires boardSize, xPlayerId and oPlayerId.");
        }

        TicTacToeConfig? config;
        try
        {
            config = JsonSerializer.Deserialize<TicTacToeConfig>(json, GameJson.Options);
        }
        catch (JsonException)
        {
            throw new DomainException("TicTacToe.MissingConfig", "Tic-Tac-Toe config must be JSON with boardSize, xPlayerId and oPlayerId.");
        }

        if (config is null || config.BoardSize <= 0 || config.XPlayerId == Guid.Empty || config.OPlayerId == Guid.Empty)
        {
            throw new DomainException("TicTacToe.MissingConfig", "Tic-Tac-Toe requires boardSize, xPlayerId and oPlayerId.");
        }

        return config;
    }

    private static TicTacToeMove ParseMove(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new DomainException("TicTacToe.InvalidMove", "Move payload is required.");
        }

        try
        {
            return JsonSerializer.Deserialize<TicTacToeMove>(payload, GameJson.Options)
                ?? throw new JsonException();
        }
        catch (JsonException)
        {
            throw new DomainException("TicTacToe.InvalidMove", "Move payload must be JSON with 'row' and 'col'.");
        }
    }
}

/// <summary>Board state: grid of marks (null = empty). Opaque server state, not the wire contract.</summary>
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

    /// <summary>Serializes the opaque stored board (row-major cells).</summary>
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

    /// <summary>Projects the board into the per-player view contract.</summary>
    public TicTacToeView ToView(int size)
    {
        var cells = new string?[size * size];
        for (var row = 0; row < size; row++)
        {
            for (var col = 0; col < size; col++)
            {
                cells[row * size + col] = _grid[row, col];
            }
        }

        return new TicTacToeView(size, cells);
    }
}
