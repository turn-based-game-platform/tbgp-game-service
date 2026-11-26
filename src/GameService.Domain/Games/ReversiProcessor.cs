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
public sealed class ReversiProcessor(JsonSerializerOptions jsonOptions) : IGameProcessor
{
    public const string GameTypeKey = "reversi";
    public const int DefaultSize = 8;

    // The board is even-sided (the four centre discs need a centre); the smallest that leaves a game, and the largest played.
    public const int MinSize = 4;
    public const int MaxSize = 16;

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

    // Seats decide the colours (first = Black), so the config is just the board size.
    public JsonElement CreateConfig(JsonElement proposedConfig, IReadOnlyList<Guid> participantIds)
    {
        GameProposal.RequirePlayers(participantIds, 2, ReversiErrors.PlayerCount);
        var proposal = GameProposal.Read<ReversiConfig>(proposedConfig, jsonOptions, ReversiErrors.InvalidConfig);

        // No size (zero) takes the default; a size given is checked now, not stored to fail at the first move.
        var size = proposal is null || proposal.BoardSize == 0 ? DefaultSize : proposal.BoardSize;
        if (!IsPlayable(size))
        {
            throw GameRefusal.Illegal(ReversiErrors.InvalidConfig, $"Board size must be an even number between {MinSize} and {MaxSize}.",
                new Dictionary<string, object> { ["min"] = MinSize, ["max"] = MaxSize });
        }

        return JsonSerializer.SerializeToElement(new ReversiConfig(size), jsonOptions);
    }

    public SetupResult ApplySetup(GameState state, JsonElement setup, Guid playerId)
        => throw GameRefusal.Conflict(ReversiErrors.NoSetup, "Reversi has no setup phase; board size is creation config.");

    // No hidden information: every player sees the full board, projected into the view contract.
    public JsonElement GetPlayerView(GameState state, Guid targetPlayerId)
    {
        var board = Board.Load(state, jsonOptions);
        return JsonSerializer.SerializeToElement(new ReversiView(board.Size, board.Cells), jsonOptions);
    }

    public TurnResult ApplyTurn(GameState state, TurnAction action, Guid playerId)
    {
        var board = Board.Load(state, jsonOptions);

        if (action.Type == TurnAction.Finish.Type)
        {
            return new TurnResult(playerId, IsFinished: true, board.ToState(jsonOptions), Move: null,
                Outcome: GameOutcome.Aborted(state.ParticipantIds, GameEndReasons.Finished));
        }

        if (action.Type != TurnAction.MoveType)
        {
            throw GameRefusal.Illegal(ReversiErrors.InvalidAction, $"Action '{action.Type}' is not supported.");
        }

        var color = ColorOf(state, playerId);
        var opponentColor = color == Black ? White : Black;

        var move = ParseMove(action.Payload, board.Size);
        var flips = board.Flips(move.Row, move.Col, color);
        if (flips.Count == 0)
        {
            throw GameRefusal.Illegal(ReversiErrors.IllegalMove, $"Placing at ({move.Row},{move.Col}) flips nothing.",
                new Dictionary<string, object> { ["row"] = move.Row, ["col"] = move.Col });
        }

        board.Set(move.Row, move.Col, color);
        foreach (var (r, c) in flips)
        {
            board.Set(r, c, color);
        }

        var recorded = JsonSerializer.SerializeToElement(move, jsonOptions);

        // Decide who moves next: the opponent if they have a move; otherwise the same player (opponent
        // is auto-passed) if THEY still have one; otherwise the game is over.
        if (board.HasMove(opponentColor))
        {
            return new TurnResult(PlayerOf(state, opponentColor), IsFinished: false, board.ToState(jsonOptions), Move: recorded);
        }

        if (board.HasMove(color))
        {
            return new TurnResult(playerId, IsFinished: false, board.ToState(jsonOptions), Move: recorded);
        }

        return new TurnResult(playerId, IsFinished: true, board.ToState(jsonOptions), Move: recorded,
            Outcome: Decide(state, board));
    }

    private static GameOutcome Decide(GameState state, Board board)
    {
        var black = board.Count(Black);
        var white = board.Count(White);
        if (black == white)
        {
            return GameOutcome.Draw(state.ParticipantIds, ReversiEndReasons.EqualDiscs);
        }

        var winnerColor = black > white ? Black : White;
        var winner = PlayerOf(state, winnerColor);
        return GameOutcome.SingleWinner(winner, state.ParticipantIds.Where(p => p != winner), ReversiEndReasons.MoreDiscs);
    }

    private static string ColorOf(GameState state, Guid playerId)
    {
        var index = state.ParticipantIds.ToList().IndexOf(playerId);
        return index == 0 ? Black : White;
    }

    private static Guid PlayerOf(GameState state, string color)
        => color == Black ? state.ParticipantIds[0] : state.ParticipantIds[1];

    private ReversiMove ParseMove(JsonElement? payload, int size)
    {
        if (payload is not { ValueKind: JsonValueKind.Object } json)
        {
            throw InvalidMove();
        }

        ReversiMove? move;
        try
        {
            move = json.Deserialize<ReversiMove>(jsonOptions);
        }
        catch (JsonException)
        {
            throw InvalidMove();
        }

        if (move is null)
        {
            throw InvalidMove();
        }

        if (move.Row < 0 || move.Row >= size || move.Col < 0 || move.Col >= size)
        {
            throw GameRefusal.Illegal(ReversiErrors.OutOfBounds, $"Move ({move.Row},{move.Col}) is out of bounds.",
                new Dictionary<string, object> { ["row"] = move.Row, ["col"] = move.Col, ["size"] = size });
        }

        return move;
    }

    private static bool IsPlayable(int size) => size is >= MinSize and <= MaxSize && size % 2 == 0;

    private static DomainException InvalidMove()
        => GameRefusal.Illegal(ReversiErrors.InvalidMove, "Move payload must be a JSON object with 'row' and 'col'.");

    /// <summary>Board state: size + a row-major grid of "B" / "W" / null. The opaque stored BoardState.</summary>
    private sealed class Board
    {
        public int Size { get; set; }
        public string?[] Cells { get; set; } = [];

        public static Board Load(GameState state, JsonSerializerOptions jsonOptions)
        {
            if (!state.BoardState.IsEmptyJson())
            {
                return state.BoardState.Deserialize<Board>(jsonOptions)!;
            }

            return Fresh(ReadSize(state.ConfigJson, jsonOptions));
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

        public JsonElement ToState(JsonSerializerOptions jsonOptions) => JsonSerializer.SerializeToElement(this, jsonOptions);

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

        // The session's stored config is the server's, checked at creation: one that cannot be read, or holds a size the
        // game cannot be played on, is a state the game cannot go on from (409) — never replaced by the default.
        private static int ReadSize(JsonElement config, JsonSerializerOptions jsonOptions)
        {
            ReversiConfig? cfg;
            try
            {
                cfg = config.Deserialize<ReversiConfig>(jsonOptions);
            }
            catch (JsonException)
            {
                throw StoredConfigUnplayable();
            }

            return cfg is not null && IsPlayable(cfg.BoardSize) ? cfg.BoardSize : throw StoredConfigUnplayable();
        }

        private static DomainException StoredConfigUnplayable()
            => GameRefusal.Conflict(ReversiErrors.InvalidConfig, "The session's board size cannot be played on.");
    }
}
