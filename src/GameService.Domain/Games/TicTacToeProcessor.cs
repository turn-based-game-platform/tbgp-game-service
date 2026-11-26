using System.Text.Json;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Tic-Tac-Toe processor. Board size is chosen at session start (config). The first
/// participant (X) moves first; the second (O) follows. Board state is a JSON object
/// holding the grid. Its wire contract lives in <c>TicTacToeContracts.cs</c>.
/// </summary>
public sealed class TicTacToeProcessor(JsonSerializerOptions jsonOptions) : IGameProcessor
{
    public const string GameTypeKey = "tictactoe";
    public const int DefaultBoardSize = 3;

    // A line fills the board's side: below three it is no game, and past ten a line is all but impossible while every
    // turn journals the whole board.
    public const int MinBoardSize = 3;
    public const int MaxBoardSize = 10;

    public string GameType => GameTypeKey;

    public bool RequiresSetup => false;

    // The first seat (the inviter) plays X and moves first; the second plays O.
    public JsonElement CreateConfig(JsonElement proposedConfig, IReadOnlyList<Guid> participantIds)
    {
        GameProposal.RequirePlayers(participantIds, 2, TicTacToeErrors.PlayerCount);
        var proposal = GameProposal.Read<TicTacToeProposal>(proposedConfig, jsonOptions, TicTacToeErrors.InvalidConfig);

        // No size (zero) takes the default; a size given is the one played — one outside the limits is refused, not replaced.
        var size = proposal is null || proposal.BoardSize == 0 ? DefaultBoardSize : proposal.BoardSize;
        if (!IsPlayable(size))
        {
            throw GameRefusal.Illegal(TicTacToeErrors.InvalidConfig,
                $"Board size must be between {MinBoardSize} and {MaxBoardSize}.",
                new Dictionary<string, object> { ["min"] = MinBoardSize, ["max"] = MaxBoardSize });
        }

        return JsonSerializer.SerializeToElement(new TicTacToeConfig(size, participantIds[0], participantIds[1]), jsonOptions);
    }

    public SetupResult ApplySetup(GameState state, JsonElement setup, Guid playerId)
        => throw GameRefusal.Conflict(TicTacToeErrors.NoSetup, "Tic-Tac-Toe has no setup phase; board size is creation config.");

    // No hidden information: every player sees the full board, projected into the view contract.
    public JsonElement GetPlayerView(GameState state, Guid targetPlayerId)
    {
        var config = ParseConfig(state.ConfigJson);
        var board = TicTacToeBoard.FromState(state.BoardState, config.BoardSize);
        return JsonSerializer.SerializeToElement(board.ToView(config.BoardSize), jsonOptions);
    }

    public TurnResult ApplyTurn(GameState state, TurnAction action, Guid playerId)
    {
        if (action.Type == TurnAction.Finish.Type)
        {
            // A player ending the game early, with no three-in-a-row, = abandon (no result).
            return new TurnResult(playerId, IsFinished: true, NewBoardState: state.BoardState, Move: null,
                Outcome: GameOutcome.Aborted(state.ParticipantIds, GameEndReasons.Finished));
        }

        if (action.Type != TurnAction.MoveType)
        {
            throw GameRefusal.Illegal(TicTacToeErrors.InvalidAction, $"Action '{action.Type}' is not supported.");
        }

        var config = ParseConfig(state.ConfigJson);
        var board = TicTacToeBoard.FromState(state.BoardState, config.BoardSize);

        var move = ParseMove(action.Payload);
        var mark = playerId == config.XPlayerId ? "X" : "O";

        if (move.Row < 0 || move.Row >= config.BoardSize || move.Col < 0 || move.Col >= config.BoardSize)
        {
            throw GameRefusal.Illegal(TicTacToeErrors.OutOfBounds, $"Move ({move.Row},{move.Col}) is out of bounds.",
                new Dictionary<string, object> { ["row"] = move.Row, ["col"] = move.Col, ["size"] = config.BoardSize });
        }

        if (board.Get(move.Row, move.Col) is not null)
        {
            throw GameRefusal.Illegal(TicTacToeErrors.CellOccupied, $"Cell ({move.Row},{move.Col}) is already occupied.",
                new Dictionary<string, object> { ["row"] = move.Row, ["col"] = move.Col });
        }

        board.Set(move.Row, move.Col, mark);
        var recorded = JsonSerializer.SerializeToElement(move, jsonOptions);

        var winner = board.GetWinner();
        if (winner is not null)
        {
            var winnerId = winner == "X" ? config.XPlayerId : config.OPlayerId;
            var losers = state.ParticipantIds.Where(p => p != winnerId);
            return new TurnResult(winnerId, IsFinished: true, NewBoardState: board.ToState(jsonOptions), Move: recorded,
                Outcome: GameOutcome.SingleWinner(winnerId, losers, TicTacToeEndReasons.ThreeInARow));
        }

        if (board.IsFull())
        {
            return new TurnResult(playerId, IsFinished: true, NewBoardState: board.ToState(jsonOptions), Move: recorded,
                Outcome: GameOutcome.Draw(state.ParticipantIds, TicTacToeEndReasons.BoardFull));
        }

        var next = playerId == config.XPlayerId ? config.OPlayerId : config.XPlayerId;
        return new TurnResult(next, IsFinished: false, NewBoardState: board.ToState(jsonOptions), Move: recorded);
    }

    private TicTacToeConfig ParseConfig(JsonElement config)
    {
        if (config.IsEmptyJson())
        {
            throw MissingConfig();
        }

        TicTacToeConfig? parsed;
        try
        {
            parsed = config.Deserialize<TicTacToeConfig>(jsonOptions);
        }
        catch (JsonException)
        {
            throw MissingConfig();
        }

        if (parsed is null || !IsPlayable(parsed.BoardSize) || parsed.XPlayerId == Guid.Empty || parsed.OPlayerId == Guid.Empty)
        {
            throw MissingConfig();
        }

        return parsed;
    }

    private static bool IsPlayable(int size) => size is >= MinBoardSize and <= MaxBoardSize;

    // The session's stored config is the server's, built at creation: one that cannot be read is a state the game cannot
    // be played from (409), not a move the player got wrong.
    private static DomainException MissingConfig()
        => GameRefusal.Conflict(TicTacToeErrors.MissingConfig, "Tic-Tac-Toe requires boardSize, xPlayerId and oPlayerId.");

    private TicTacToeMove ParseMove(JsonElement? payload)
    {
        if (payload is not { ValueKind: JsonValueKind.Object } move)
        {
            throw InvalidMove();
        }

        try
        {
            return move.Deserialize<TicTacToeMove>(jsonOptions) ?? throw new JsonException();
        }
        catch (JsonException)
        {
            throw InvalidMove();
        }
    }

    private static DomainException InvalidMove()
        => GameRefusal.Illegal(TicTacToeErrors.InvalidMove, "Move payload must be a JSON object with 'row' and 'col'.");
}

/// <summary>Board state: grid of marks (null = empty). Opaque server state, not the wire contract.</summary>
public sealed class TicTacToeBoard
{
    private readonly string?[,] _grid;

    private TicTacToeBoard(int size) => _grid = new string?[size, size];

    public static TicTacToeBoard FromState(JsonElement state, int size)
    {
        var board = new TicTacToeBoard(size);
        if (state.IsEmptyJson() || !state.TryGetProperty("cells", out var cells))
        {
            return board;
        }

        var i = 0;
        foreach (var cell in cells.EnumerateArray())
        {
            var row = i / size;
            var col = i % size;
            board._grid[row, col] = cell.ValueKind == JsonValueKind.Null ? null : cell.GetString();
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

    /// <summary>The opaque stored board (row-major cells), with the platform JSON policy.</summary>
    public JsonElement ToState(JsonSerializerOptions jsonOptions)
        => JsonSerializer.SerializeToElement(new { cells = RowMajorCells() }, jsonOptions);

    /// <summary>Projects the board into the per-player view contract.</summary>
    public TicTacToeView ToView(int size) => new(size, RowMajorCells());

    private string?[] RowMajorCells()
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

        return cells;
    }
}
