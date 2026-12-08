using System.Text.Json;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Battleship: a hidden-state game with a per-player setup phase. Each player places a fleet during
/// Setup; play is a sequence of shots at the opponent's board — a hit keeps the turn (dynamic turn),
/// a miss passes it, and sinking the opponent's whole fleet wins. Board size is creation config
/// (10..20); the fleet scales to keep ~20% board density. The server never reveals an opponent's
/// un-hit ships (see <see cref="GetPlayerView"/>) — that is the anti-cheat boundary. Wire contract:
/// <c>BattleshipContracts.cs</c>.
/// </summary>
public sealed class BattleshipProcessor(JsonSerializerOptions jsonOptions) : IGameProcessor
{
    public const string GameTypeKey = "battleship";

    public const int MinSize = 10;
    public const int MaxSize = 20;

    public string GameType => GameTypeKey;

    public bool RequiresSetup => true;

    // Seats carry no game meaning here (both place a fleet), so the config is just the board size.
    public JsonElement CreateConfig(JsonElement proposedConfig, IReadOnlyList<Guid> participantIds)
    {
        GameProposal.RequirePlayers(participantIds, 2, BattleshipErrors.PlayerCount);
        var proposal = GameProposal.Read<BattleshipConfig>(proposedConfig, jsonOptions, BattleshipErrors.InvalidConfig);

        // No size (zero) takes the minimum; a size given is checked now, not stored to fail at the first setup.
        var size = proposal is null || proposal.BoardSize == 0 ? MinSize : proposal.BoardSize;
        if (!IsPlayable(size))
        {
            throw GameRefusal.Illegal(BattleshipErrors.InvalidConfig, $"Board size must be between {MinSize} and {MaxSize}.",
                new Dictionary<string, object> { ["min"] = MinSize, ["max"] = MaxSize });
        }

        return JsonSerializer.SerializeToElement(new BattleshipConfig(size), jsonOptions);
    }

    public SetupResult ApplySetup(GameState state, JsonElement setup, Guid playerId)
    {
        var board = BsBoard.Load(state, jsonOptions);
        var ships = ParseShips(setup);
        ValidateFleet(ships, board.Size);

        board.Players[playerId.ToString()] = new BsPlayer { Ships = ships };

        var allReady = state.ParticipantIds.All(p => board.Players.ContainsKey(p.ToString()));
        return new SetupResult(board.ToState(jsonOptions), allReady);
    }

    public TurnResult ApplyTurn(GameState state, TurnAction action, Guid playerId)
    {
        var board = BsBoard.Load(state, jsonOptions);

        if (action.Type == TurnAction.Finish.Type)
        {
            // Ending early with no result = abandon.
            return new TurnResult(playerId, IsFinished: true, board.ToState(jsonOptions), Move: null,
                Outcome: GameOutcome.Aborted(state.ParticipantIds, GameEndReasons.Finished));
        }

        if (action.Type != TurnAction.MoveType)
        {
            throw GameRefusal.Illegal(BattleshipErrors.InvalidAction, $"Action '{action.Type}' is not supported.");
        }

        var opponentId = state.ParticipantIds.First(p => p != playerId);
        if (!board.Players.TryGetValue(opponentId.ToString(), out var opponent))
        {
            throw GameRefusal.Conflict(BattleshipErrors.NotReady, "The opponent has no board yet.");
        }

        var shot = ParseShot(action.Payload, board.Size);
        var cell = new CellCoord(shot.Row, shot.Col);
        if (opponent.Shots.Contains(cell))
        {
            throw GameRefusal.Illegal(BattleshipErrors.AlreadyShot, $"Cell ({shot.Row},{shot.Col}) was already shot.",
                new Dictionary<string, object> { ["row"] = shot.Row, ["col"] = shot.Col });
        }

        opponent.Shots.Add(cell);
        var recorded = JsonSerializer.SerializeToElement(shot, jsonOptions);

        var opponentShips = opponent.ShipCells();
        var hit = opponentShips.Contains(cell);
        if (hit && opponentShips.IsSubsetOf(opponent.Shots))
        {
            return new TurnResult(playerId, IsFinished: true, board.ToState(jsonOptions), Move: recorded,
                Outcome: GameOutcome.SingleWinner(
                    playerId, state.ParticipantIds.Where(p => p != playerId), BattleshipEndReasons.AllShipsSunk));
        }

        // A hit keeps the turn with the shooter; a miss passes it to the opponent.
        var next = hit ? playerId : opponentId;
        return new TurnResult(next, IsFinished: false, board.ToState(jsonOptions), Move: recorded);
    }

    public JsonElement GetPlayerView(GameState state, Guid targetPlayerId)
    {
        var board = BsBoard.Load(state, jsonOptions);
        board.Players.TryGetValue(targetPlayerId.ToString(), out var me);

        var opponentId = state.ParticipantIds.FirstOrDefault(p => p != targetPlayerId);
        board.Players.TryGetValue(opponentId.ToString(), out var opponent);

        // My own board is fully visible (my ships + shots I have received). The opponent's board shows
        // ONLY the shots I have fired (as hit/miss); their un-hit ships are never sent.
        var view = new BattleshipView(
            board.Size,
            state.ParticipantIds.All(p => board.Players.ContainsKey(p.ToString())),
            me is null ? null : new BattleshipOwnBoard(me.Ships, me.Shots),
            opponent is null ? null : OpponentBoard(opponent));

        return JsonSerializer.SerializeToElement(view, jsonOptions);
    }

    // The opponent's ship cells are gathered once for all of the shots.
    private static BattleshipOpponentBoard OpponentBoard(BsPlayer opponent)
    {
        var ships = opponent.ShipCells();
        return new BattleshipOpponentBoard(
            opponent.Shots.Select(s => new BattleshipShotResult(s.Row, s.Col, ships.Contains(s))).ToList());
    }

    /// <summary>
    /// The fleet required for a given board size. Classic 10x10 is {len4:1, len3:2, len2:3, len1:4}
    /// (10 ships, 20 cells = 20% density). Larger boards scale the per-length counts by round(N^2/100),
    /// so ship count grows ~quadratically while density stays ~20% (lengths stay 1..4).
    /// </summary>
    public static IReadOnlyDictionary<int, int> Fleet(int size)
    {
        var m = Math.Max(1, (int)Math.Round(size * size / 100.0));
        return new Dictionary<int, int> { [4] = 1 * m, [3] = 2 * m, [2] = 3 * m, [1] = 4 * m };
    }

    private List<List<CellCoord>> ParseShips(JsonElement setup)
    {
        if (setup.ValueKind != JsonValueKind.Object)
        {
            throw GameRefusal.Illegal(BattleshipErrors.InvalidSetup, "Setup must be a JSON object with a 'ships' array.");
        }

        try
        {
            var parsed = setup.Deserialize<BattleshipSetup>(jsonOptions);
            if (parsed?.Ships is null)
            {
                throw GameRefusal.Illegal(BattleshipErrors.InvalidSetup, "Setup must contain a 'ships' array.");
            }

            return parsed.Ships.Select(s => s.ToList()).ToList();
        }
        catch (JsonException)
        {
            throw GameRefusal.Illegal(BattleshipErrors.InvalidSetup,
                "Setup must be a JSON object with a 'ships' array of ships, each an array of {row,col} cells.");
        }
    }

    private static void ValidateFleet(List<List<CellCoord>> ships, int size)
    {
        var occupied = new HashSet<CellCoord>();

        foreach (var ship in ships)
        {
            if (ship.Count == 0)
            {
                throw GameRefusal.Illegal(BattleshipErrors.InvalidShip, "A ship has no cells.");
            }

            foreach (var cell in ship)
            {
                if (cell.Row < 0 || cell.Row >= size || cell.Col < 0 || cell.Col >= size)
                {
                    throw GameRefusal.Illegal(BattleshipErrors.OutOfBounds, "A ship cell is out of bounds.",
                        new Dictionary<string, object> { ["row"] = cell.Row, ["col"] = cell.Col, ["size"] = size });
                }
            }

            if (!IsStraightContiguous(ship))
            {
                throw GameRefusal.Illegal(BattleshipErrors.InvalidShip,
                    "A ship must be a straight, contiguous horizontal or vertical line.");
            }

            foreach (var cell in ship)
            {
                if (!occupied.Add(cell))
                {
                    throw GameRefusal.Illegal(BattleshipErrors.Overlap, "Ships overlap.");
                }
            }
        }

        // Classic rule: ships must not touch, even diagonally.
        foreach (var ship in ships)
        {
            foreach (var cell in ship)
            {
                for (var dr = -1; dr <= 1; dr++)
                {
                    for (var dc = -1; dc <= 1; dc++)
                    {
                        if (dr == 0 && dc == 0)
                        {
                            continue;
                        }

                        var neighbour = new CellCoord(cell.Row + dr, cell.Col + dc);
                        if (occupied.Contains(neighbour) && !ship.Contains(neighbour))
                        {
                            throw GameRefusal.Illegal(BattleshipErrors.Touching, "Ships must not touch, even diagonally.");
                        }
                    }
                }
            }
        }

        // Counts must match the required fleet for this board size.
        var required = Fleet(size);
        var actual = ships.GroupBy(s => s.Count).ToDictionary(g => g.Key, g => g.Count());
        foreach (var (length, count) in required)
        {
            if (!actual.TryGetValue(length, out var have) || have != count)
            {
                throw GameRefusal.Illegal(BattleshipErrors.WrongFleet,
                    $"Fleet must have exactly {count} ship(s) of length {length} for a {size}x{size} board.",
                    new Dictionary<string, object> { ["length"] = length, ["expected"] = count, ["actual"] = have, ["size"] = size });
            }
        }

        if (actual.Keys.Any(len => !required.ContainsKey(len)))
        {
            throw GameRefusal.Illegal(BattleshipErrors.WrongFleet,
                $"Fleet contains a ship of an unexpected length for a {size}x{size} board.");
        }
    }

    private static bool IsStraightContiguous(List<CellCoord> ship)
    {
        if (ship.Count == 1)
        {
            return true;
        }

        var rows = ship.Select(c => c.Row).Distinct().ToList();
        var cols = ship.Select(c => c.Col).Distinct().ToList();

        if (rows.Count == 1)
        {
            return IsConsecutive(ship.Select(c => c.Col).OrderBy(x => x).ToList());
        }

        if (cols.Count == 1)
        {
            return IsConsecutive(ship.Select(c => c.Row).OrderBy(x => x).ToList());
        }

        return false;
    }

    private static bool IsConsecutive(List<int> ordered)
    {
        for (var i = 1; i < ordered.Count; i++)
        {
            if (ordered[i] != ordered[i - 1] + 1)
            {
                return false;
            }
        }

        return true;
    }

    private BattleshipShot ParseShot(JsonElement? payload, int size)
    {
        if (payload is not { ValueKind: JsonValueKind.Object } json)
        {
            throw InvalidShot();
        }

        BattleshipShot? shot;
        try
        {
            shot = json.Deserialize<BattleshipShot>(jsonOptions);
        }
        catch (JsonException)
        {
            throw InvalidShot();
        }

        if (shot is null)
        {
            throw InvalidShot();
        }

        if (shot.Row < 0 || shot.Row >= size || shot.Col < 0 || shot.Col >= size)
        {
            throw GameRefusal.Illegal(BattleshipErrors.OutOfBounds, $"Shot ({shot.Row},{shot.Col}) is out of bounds.",
                new Dictionary<string, object> { ["row"] = shot.Row, ["col"] = shot.Col, ["size"] = size });
        }

        return shot;
    }

    private static bool IsPlayable(int size) => size is >= MinSize and <= MaxSize;

    private static DomainException InvalidShot()
        => GameRefusal.Illegal(BattleshipErrors.InvalidMove, "Shot payload must be a JSON object with 'row' and 'col'.");

    // --- Internal opaque server state (full fleets + shots of BOTH players, never sent as-is) ---

    private sealed class BsBoard
    {
        public int Size { get; set; }
        public Dictionary<string, BsPlayer> Players { get; set; } = [];

        public static BsBoard Load(GameState state, JsonSerializerOptions jsonOptions)
        {
            if (!state.BoardState.IsEmptyJson())
            {
                return state.BoardState.Deserialize<BsBoard>(jsonOptions) ?? Fresh(state, jsonOptions);
            }

            return Fresh(state, jsonOptions);
        }

        private static BsBoard Fresh(GameState state, JsonSerializerOptions jsonOptions) =>
            new() { Size = ReadSize(state.ConfigJson, jsonOptions) };

        public JsonElement ToState(JsonSerializerOptions jsonOptions) => JsonSerializer.SerializeToElement(this, jsonOptions);

        // The session's stored config is the server's, checked at creation: one that cannot be read, or holds a size the
        // game cannot be played on, is a state the game cannot go on from (409) — never replaced by the default.
        private static int ReadSize(JsonElement config, JsonSerializerOptions jsonOptions)
        {
            BattleshipConfig? cfg;
            try
            {
                cfg = config.Deserialize<BattleshipConfig>(jsonOptions);
            }
            catch (JsonException)
            {
                throw StoredConfigUnplayable();
            }

            return cfg is not null && IsPlayable(cfg.BoardSize) ? cfg.BoardSize : throw StoredConfigUnplayable();
        }

        private static DomainException StoredConfigUnplayable()
            => GameRefusal.Conflict(BattleshipErrors.InvalidConfig, "The session's board size cannot be played on.");
    }

    private sealed class BsPlayer
    {
        public List<List<CellCoord>> Ships { get; set; } = [];
        public List<CellCoord> Shots { get; set; } = [];

        public HashSet<CellCoord> ShipCells() => Ships.SelectMany(s => s).ToHashSet();
    }
}
