using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Kernel.Serialization;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Domain.Tests.Games;

[TestFixture]
public sealed class BattleshipProcessorTests
{
    private static readonly Guid A = Guid.CreateVersion7();
    private static readonly Guid B = Guid.CreateVersion7();
    private static readonly JsonSerializerOptions Json = PlatformJson.CreateDefault();
    private readonly BattleshipProcessor _p = new(Json);

    // Inputs are built from the typed wire contracts, never hand-written JSON.
    private static JsonElement J<T>(T value) => JsonSerializer.SerializeToElement(value, Json);

    private static GameState State(JsonElement boardState) =>
        new(Guid.CreateVersion7(), BattleshipProcessor.GameTypeKey, [A, B], A, 0, boardState, J(new BattleshipConfig(10)));

    private static JsonElement Shot(int row, int col) => J(new BattleshipShot(row, col));

    // A valid, non-touching 10-ship fleet (1x4, 2x3, 3x2, 4x1) laid out on even rows, shifted down by
    // `rowOffset` so two players can hold distinct, non-overlapping layouts for the hidden-info test.
    private static JsonElement FleetOn(int rowOffset) => J(new BattleshipSetup(new List<IReadOnlyList<CellCoord>>
    {
        new[] { new CellCoord(rowOffset + 0, 0), new CellCoord(rowOffset + 0, 1), new CellCoord(rowOffset + 0, 2), new CellCoord(rowOffset + 0, 3) },
        new[] { new CellCoord(rowOffset + 0, 5), new CellCoord(rowOffset + 0, 6), new CellCoord(rowOffset + 0, 7) },
        new[] { new CellCoord(rowOffset + 2, 0), new CellCoord(rowOffset + 2, 1), new CellCoord(rowOffset + 2, 2) },
        new[] { new CellCoord(rowOffset + 2, 4), new CellCoord(rowOffset + 2, 5) },
        new[] { new CellCoord(rowOffset + 4, 0), new CellCoord(rowOffset + 4, 1) },
        new[] { new CellCoord(rowOffset + 4, 3), new CellCoord(rowOffset + 4, 4) },
        new[] { new CellCoord(rowOffset + 0, 9) },
        new[] { new CellCoord(rowOffset + 2, 7) },
        new[] { new CellCoord(rowOffset + 2, 9) },
        new[] { new CellCoord(rowOffset + 4, 6) }
    }));

    private static JsonElement Fleet(params CellCoord[][] ships) =>
        J(new BattleshipSetup(ships.Select(s => (IReadOnlyList<CellCoord>)s).ToList()));

    private GameState SetupBoth(JsonElement fleetA, JsonElement fleetB)
    {
        var afterA = _p.ApplySetup(State(EmptyJson.Object), fleetA, A);
        afterA.AllReady.Should().BeFalse("only one player has placed a fleet");

        var afterB = _p.ApplySetup(State(afterA.NewBoardState), fleetB, B);
        afterB.AllReady.Should().BeTrue("both players have now placed a valid fleet");

        return State(afterB.NewBoardState);
    }

    /// <summary>Plays a real game to the end: the current mover shoots the first cell it has not shot yet.</summary>
    private TurnResult PlayToEnd(GameState start, int size)
    {
        var state = start;
        var mover = state.ParticipantIds[0];
        for (var guard = 0; guard < 10_000; guard++)
        {
            var played = false;
            for (var r = 0; r < size && !played; r++)
            {
                for (var c = 0; c < size && !played; c++)
                {
                    TurnResult result;
                    try
                    {
                        result = _p.ApplyTurn(state, TurnAction.Move(Shot(r, c)), mover);
                    }
                    catch (DomainException ex) when (ex.ErrorCode == BattleshipErrors.AlreadyShot)
                    {
                        continue; // this cell is spent; try the next one
                    }

                    played = true;
                    if (result.IsFinished)
                    {
                        return result;
                    }

                    state = state with { BoardState = result.NewBoardState, CurrentTurnParticipantId = result.NextTurnParticipantId };
                    mover = result.NextTurnParticipantId;
                }
            }

            if (!played)
            {
                throw new InvalidOperationException("the mover had no cell left to shoot but the game had not finished");
            }
        }

        throw new InvalidOperationException("the battleship game did not terminate");
    }

    [Test]
    public void CreateConfig_keepsTheProposedSize_orTakesTheMinimum()
    {
        _p.CreateConfig(J(new BattleshipConfig(14)), [A, B]).Deserialize<BattleshipConfig>(Json)
            .Should().Be(new BattleshipConfig(14));
        _p.CreateConfig(EmptyJson.Object, [A, B]).Deserialize<BattleshipConfig>(Json)
            .Should().Be(new BattleshipConfig(BattleshipProcessor.MinSize));
    }

    [TestCase(9)]
    [TestCase(21)]
    [TestCase(-10)]
    public void CreateConfig_aSizeTheGameCannotBePlayedOn_isRefusedAtOnce(int size)
    {
        // Refused at creation, not stored to fail at the first setup.
        var act = () => _p.CreateConfig(J(new BattleshipConfig(size)), [A, B]);

        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(BattleshipErrors.InvalidConfig);
    }

    [Test]
    public void CreateConfig_optionsThatCannotBeRead_areRefused_notReplacedByTheDefault()
    {
        var act = () => _p.CreateConfig(JsonSerializer.SerializeToElement(new { boardSize = "large" }), [A, B]);

        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(BattleshipErrors.InvalidConfig);
    }

    [Test]
    public void ApplySetup_withoutAnObjectPayload_throws()
    {
        var act = () => _p.ApplySetup(State(EmptyJson.Object), default, A);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(BattleshipErrors.InvalidSetup);
    }

    [Test]
    public void Fleet_scales_quadratically_in_count_keeping_classic_lengths()
    {
        BattleshipProcessor.Fleet(10).Should().BeEquivalentTo(new Dictionary<int, int> { [4] = 1, [3] = 2, [2] = 3, [1] = 4 });
        BattleshipProcessor.Fleet(20).Should().BeEquivalentTo(new Dictionary<int, int> { [4] = 4, [3] = 8, [2] = 12, [1] = 16 });
    }

    [Test]
    public void FullGame_fromSetupToSunkFleet_hasExactlyOneWinner()
    {
        var state = SetupBoth(FleetOn(0), FleetOn(5));

        var result = PlayToEnd(state, 10);

        result.IsFinished.Should().BeTrue();
        result.Outcome!.Kind.Should().Be(GameEndKind.Decided);
        result.Outcome.Reason.Should().Be("AllShipsSunk");
        result.Outcome.Results.Count(r => r.Standing == ParticipantStanding.Won).Should().Be(1);
        result.Outcome.Results.Count(r => r.Standing == ParticipantStanding.Lost).Should().Be(1);
    }

    [Test]
    public void ApplySetup_validFleet_marksPlayerReady_andAllReadyOnlyWhenBoth()
    {
        // Covered by the AllReady assertions inside SetupBoth.
        SetupBoth(FleetOn(0), FleetOn(5));
    }

    [Test]
    public void ApplyTurn_hit_keepsTurn_miss_passes()
    {
        var state = SetupBoth(FleetOn(0), FleetOn(5));

        // (5,0) is a cell of B's fleet → hit → the shooter keeps the turn.
        var hit = _p.ApplyTurn(state, TurnAction.Move(Shot(5, 0)), A);
        hit.IsFinished.Should().BeFalse();
        hit.NextTurnParticipantId.Should().Be(A, "a hit keeps the turn");

        // (1,1) is open water on B's board → miss → the turn passes.
        var miss = _p.ApplyTurn(state, TurnAction.Move(Shot(1, 1)), A);
        miss.NextTurnParticipantId.Should().Be(B, "a miss passes the turn");
    }

    [Test]
    public void ApplyTurn_alreadyShotCell_throws()
    {
        var state = SetupBoth(FleetOn(0), FleetOn(5));

        var hit = _p.ApplyTurn(state, TurnAction.Move(Shot(5, 0)), A); // hit keeps the turn
        var next = state with { BoardState = hit.NewBoardState, CurrentTurnParticipantId = hit.NextTurnParticipantId };

        var act = () => _p.ApplyTurn(next, TurnAction.Move(Shot(5, 0)), A);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(BattleshipErrors.AlreadyShot);
    }

    [Test]
    public void GetPlayerView_hidesOpponentUnhitShips_butShowsOwn()
    {
        // A's fleet is on rows 0,2,4; B's on rows 5,7,9. A's view must show its own rows, never B's.
        var state = SetupBoth(FleetOn(0), FleetOn(5));

        var raw = _p.GetPlayerView(state, A);
        var view = raw.Deserialize<BattleshipView>(Json)!;

        view.SetupComplete.Should().BeTrue();
        view.You!.Ships.Should().HaveCount(10, "A sees its whole own fleet");
        view.You.Ships.SelectMany(s => s).Should().OnlyContain(c => c.Row == 0 || c.Row == 2 || c.Row == 4);
        view.Opponent!.Shots.Should().BeEmpty("A has fired nothing, so nothing of B's board is known");

        // The typed read ignores unknown fields, so also guard the raw JSON: B's rows never leave the server.
        raw.GetRawText().Should().NotContain("\"row\":5", "B's un-hit ships must never be sent");
        raw.GetRawText().Should().NotContain("\"row\":7");
    }

    [Test]
    public void GetPlayerView_opponentBoard_showsOnlyMyShots_withTheirResult()
    {
        var state = SetupBoth(FleetOn(0), FleetOn(5));

        // A hits B at (5,0) (keeps the turn), then misses at (1,1).
        var hit = _p.ApplyTurn(state, TurnAction.Move(Shot(5, 0)), A);
        state = state with { BoardState = hit.NewBoardState, CurrentTurnParticipantId = hit.NextTurnParticipantId };
        var miss = _p.ApplyTurn(state, TurnAction.Move(Shot(1, 1)), A);
        state = state with { BoardState = miss.NewBoardState, CurrentTurnParticipantId = miss.NextTurnParticipantId };

        var forA = _p.GetPlayerView(state, A).Deserialize<BattleshipView>(Json)!;
        var forB = _p.GetPlayerView(state, B).Deserialize<BattleshipView>(Json)!;

        forA.Opponent!.Shots.Should().BeEquivalentTo(new[]
        {
            new BattleshipShotResult(5, 0, Hit: true),
            new BattleshipShotResult(1, 1, Hit: false)
        });
        forB.You!.ShotsReceived.Should().BeEquivalentTo(new[] { new CellCoord(5, 0), new CellCoord(1, 1) },
            "B sees every shot fired at its own board");
        forB.Opponent!.Shots.Should().BeEmpty("B has not fired yet");
    }

    [Test]
    public void ApplySetup_wrongCounts_throws()
    {
        var act = () => _p.ApplySetup(State(EmptyJson.Object), Fleet([new CellCoord(0, 0)]), A);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(BattleshipErrors.WrongFleet);
    }

    [Test]
    public void ApplySetup_overlappingShips_throws()
    {
        var act = () => _p.ApplySetup(State(EmptyJson.Object), Fleet([new CellCoord(0, 0)], [new CellCoord(0, 0)]), A);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().BeOneOf(BattleshipErrors.Overlap, BattleshipErrors.Touching, BattleshipErrors.WrongFleet);
    }

    [Test]
    public void ApplySetup_touchingShips_throws()
    {
        // Two single-cell ships diagonally adjacent → touching.
        var act = () => _p.ApplySetup(State(EmptyJson.Object), Fleet([new CellCoord(0, 0)], [new CellCoord(1, 1)]), A);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().BeOneOf(BattleshipErrors.Touching, BattleshipErrors.WrongFleet);
    }

    [Test]
    public void ApplySetup_outOfBounds_throws()
    {
        var act = () => _p.ApplySetup(State(EmptyJson.Object), Fleet([new CellCoord(99, 99)]), A);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(BattleshipErrors.OutOfBounds);
    }

    [Test]
    public void ApplySetup_withAFieldBeyondTheSetupContract_throws()
    {
        // A valid fleet; only the extra field is wrong.
        var setup = J(new { ships = FleetOn(0).GetProperty("ships"), note = "kept" });

        var act = () => _p.ApplySetup(State(EmptyJson.Object), setup, A);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(BattleshipErrors.InvalidSetup);
    }

    [Test]
    public void ApplySetup_aCellWithAFieldBeyondItsContract_throws()
    {
        var setup = J(new { ships = ShipsOf(FleetOn(0), c => new { c.Row, c.Col, note = "kept" }) });

        var act = () => _p.ApplySetup(State(EmptyJson.Object), setup, A);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(BattleshipErrors.InvalidSetup);
    }

    [Test]
    public void ApplySetup_aCellMissingACoordinate_throws_ratherThanTakingZero()
    {
        var setup = J(new { ships = ShipsOf(FleetOn(0), c => new { c.Row }) });

        var act = () => _p.ApplySetup(State(EmptyJson.Object), setup, A);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(BattleshipErrors.InvalidSetup);
    }

    [Test]
    public void ApplyTurn_aShotWithAFieldBeyondTheMoveContract_throws()
    {
        // (1,1) is open water, a legal shot; only the extra field is wrong.
        var state = SetupBoth(FleetOn(0), FleetOn(5));

        var act = () => _p.ApplyTurn(state, TurnAction.Move(J(new { row = 1, col = 1, note = "kept" })), A);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(BattleshipErrors.InvalidMove);
    }

    [Test]
    public void ApplyTurn_aShotMissingACoordinate_throws_ratherThanTakingZero()
    {
        var state = SetupBoth(FleetOn(0), FleetOn(5));

        var act = () => _p.ApplyTurn(state, TurnAction.Move(J(new { col = 1 })), A);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(BattleshipErrors.InvalidMove);
    }

    // The fleet's ships with each cell written as `cell` writes it — a shape off the setup contract.
    private static List<List<T>> ShipsOf<T>(JsonElement fleet, Func<CellCoord, T> cell) =>
        fleet.Deserialize<BattleshipSetup>(Json)!.Ships.Select(s => s.Select(cell).ToList()).ToList();
}
