using System.Text.Json;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Reversi / Othello: a perfect-information board game (no setup phase, no hidden state). The first
/// participant plays Black (moves first), the second plays White. A move places a disc that brackets
/// one or more opponent discs in a straight line and flips them. A player with no legal move is
/// auto-passed; when neither can move (or the board is full) the game ends — more discs wins, equal is
/// a draw. Board size is creation config (even, default 8). Wire contract: <c>ReversiContracts.cs</c>.
/// </summary>
public sealed class ReversiProcessor : IGameProcessor
{
    public const string GameTypeKey = "reversi";
    public const int DefaultSize = 8;

    private const string Black = "B";
    private const string White = "W";

    private static readonly (int Dr, int Dc)[] Directions =
    [
        (-1, -1), (-1, 0), (-1, 1),
        (0, -1), (0, 1),
        (1, -1), (1, 0), (1, 1)
    ];

    public string GameType => GameTypeKey;

    public bool RequiresSetup => false;

    public SetupResult ApplySetup(GameState state, string setupJson, Guid playerId)
        => throw new DomainException("Reversi.NoSetup", "Reversi has no setup phase; board size is creation config.");

    // No hidden information: every player sees the full board, projected into the view contract.
    public string GetPlayerView(GameState state, Guid targetPlayerId)
    {
        var board = Board.Load(state);
        return JsonSerializer.Serialize(new ReversiView(board.Size, board.Cells), GameJson.Options);
    }

    public TurnResult ApplyTurn(GameState state, TurnAction action, Guid playerId)
    {
        var board = Board.Load(state);

        if (action.Type == TurnAction.Finish.Type)
        {
            return new TurnResult(playerId, IsFinished: true, board.ToJson(),
                Outcome: GameOutcome.Aborted(state.ParticipantIds, "Finished"));
        }

        if (action.Type != "Move")
        {
            throw new DomainException("Reversi.InvalidAction", $"Action '{action.Type}' is not supported.");
        }

        var color = ColorOf(state, playerId);
        var opponentColor = color == Black ? White : Black;

        var (row, col) = ParseMove(action.Payload, board.Size);
        var flips = board.Flips(row, col, color);
        if (flips.Count == 0)
        {
            throw new DomainException("Reversi.IllegalMove", $"Placing at ({row},{col}) flips nothing.",
                new Dictionary<string, object> { ["row"] = row, ["col"] = col });
        }

        board.Set(row, col, color);
        foreach (var (r, c) in flips)
        {
            board.Set(r, c, color);
        }

        // Decide who moves next: the opponent if they have a move; otherwise the same player (opponent
        // is auto-passed) if THEY still have one; otherwise the game is over.
        if (board.HasMove(opponentColor))
        {
            return new TurnResult(PlayerOf(state, opponentColor), IsFinished: false, board.ToJson());
        }

        if (board.HasMove(color))
        {
            return new TurnResult(playerId, IsFinished: false, board.ToJson());
        }

        return new TurnResult(playerId, IsFinished: true, board.ToJson(), Outcome: Decide(state, board));
    }

    private static GameOutcome Decide(GameState state, Board board)
    {
        var black = board.Count(Black);
        var white = board.Count(White);
        if (black == white)
        {
            return GameOutcome.Draw(state.ParticipantIds, "EqualDiscs");
        }

        var winnerColor = black > white ? Black : White;
        var winner = PlayerOf(state, winnerColor);
        return GameOutcome.SingleWinner(winner, state.ParticipantIds.Where(p => p != winner), "MoreDiscs");
    }

    private static string ColorOf(GameState state, Guid playerId)
    {
        var index = state.ParticipantIds.ToList().IndexOf(playerId);
        return index == 0 ? Black : White;
    }

    private static Guid PlayerOf(GameState state, string color)
        => color == Black ? state.ParticipantIds[0] : state.ParticipantIds[1];

    private static (int Row, int Col) ParseMove(string? payload, int size)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new DomainException("Reversi.InvalidMove", "Move payload is required.");
        }

        ReversiMove? move;
        try
        {
            move = JsonSerializer.Deserialize<ReversiMove>(payload, GameJson.Options);
        }
        catch (JsonException)
        {
            throw new DomainException("Reversi.InvalidMove", "Move payload must be JSON with 'row' and 'col'.");
        }

        if (move is null)
        {
            throw new DomainException("Reversi.InvalidMove", "Move payload must be JSON with 'row' and 'col'.");
        }

        if (move.Row < 0 || move.Row >= size || move.Col < 0 || move.Col >= size)
        {
            throw new DomainException("Reversi.OutOfBounds", $"Move ({move.Row},{move.Col}) is out of bounds.",
                new Dictionary<string, object> { ["row"] = move.Row, ["col"] = move.Col, ["size"] = size });
        }

        return (move.Row, move.Col);
    }

    /// <summary>Board state: size + a row-major grid of "B" / "W" / null. The opaque stored BoardState.</summary>
    private sealed class Board
    {
        public int Size { get; set; }
        public string?[] Cells { get; set; } = [];

        public static Board Load(GameState state)
        {
            if (!string.IsNullOrWhiteSpace(state.BoardState) && state.BoardState != "{}")
            {
                return JsonSerializer.Deserialize<Board>(state.BoardState, GameJson.Options)!;
            }

            return Fresh(ReadSize(state.ConfigJson));
        }

        private static Board Fresh(int size)
        {
            var board = new Board { Size = size, Cells = new string?[size * size] };
            var a = size / 2 - 1;
            var b = size / 2;
            board.Set(a, a, White);
            board.Set(a, b, Black);
            board.Set(b, a, Black);
            board.Set(b, b, White);
            return board;
        }

        public string ToJson() => JsonSerializer.Serialize(this, GameJson.Options);

        public string? Get(int r, int c) => Cells[r * Size + c];

        public void Set(int r, int c, string? v) => Cells[r * Size + c] = v;

        public int Count(string color) => Cells.Count(x => x == color);

        /// <summary>Opponent discs that would flip if <paramref name="color"/> plays (r,c); empty = illegal.</summary>
        public List<(int, int)> Flips(int r, int c, string color)
        {
            var result = new List<(int, int)>();
            if (Get(r, c) is not null)
            {
                return result;
            }

            var opponent = color == Black ? White : Black;
            foreach (var (dr, dc) in Directions)
            {
                var line = new List<(int, int)>();
                var nr = r + dr;
                var nc = c + dc;
                while (nr >= 0 && nr < Size && nc >= 0 && nc < Size && Get(nr, nc) == opponent)
                {
                    line.Add((nr, nc));
                    nr += dr;
                    nc += dc;
                }

                // Bracketed by our own disc at the far end → the whole line flips.
                if (line.Count > 0 && nr >= 0 && nr < Size && nc >= 0 && nc < Size && Get(nr, nc) == color)
                {
                    result.AddRange(line);
                }
            }

            return result;
        }

        public bool HasMove(string color)
        {
            for (var r = 0; r < Size; r++)
            {
                for (var c = 0; c < Size; c++)
                {
                    if (Get(r, c) is null && Flips(r, c, color).Count > 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static int ReadSize(string configJson)
        {
            var size = DefaultSize;
            if (!string.IsNullOrWhiteSpace(configJson) && configJson != "{}")
            {
                try
                {
                    var cfg = JsonSerializer.Deserialize<ReversiConfig>(configJson, GameJson.Options);
                    if (cfg is not null && cfg.BoardSize > 0)
                    {
                        size = cfg.BoardSize;
                    }
                }
                catch (JsonException)
                {
                    // fall back to the default
                }
            }

            if (size < 4 || size > 16 || size % 2 != 0)
            {
                throw new DomainException("Reversi.InvalidConfig", "Board size must be an even number between 4 and 16.",
                    new Dictionary<string, object> { ["min"] = 4, ["max"] = 16 });
            }

            return size;
        }
    }
}
