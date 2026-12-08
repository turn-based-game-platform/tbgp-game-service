using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Kernel.Serialization;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Domain.Tests.Games;

[TestFixture]
public sealed class ReversiProcessorTests
{
    private static readonly Guid Black = Guid.CreateVersion7(); // participant[0] — moves first
    private static readonly Guid White = Guid.CreateVersion7();
    private static readonly JsonSerializerOptions Json = PlatformJson.CreateDefault();
    private readonly ReversiProcessor _p = new(Json);

    // Inputs are built from the typed wire contracts, never hand-written JSON.
    private static JsonElement J<T>(T value) => JsonSerializer.SerializeToElement(value, Json);

    private static GameState Fresh(int size) =>
        new(Guid.CreateVersion7(), ReversiProcessor.GameTypeKey, [Black, White], Black, 0, EmptyJson.Object, J(new ReversiConfig(size)));

    private static TurnAction Move(int row, int col) => TurnAction.Move(J(new ReversiMove(row, col)));

    /// <summary>The board as a player sees it, read through the typed view contract.</summary>
    private ReversiView ViewOf(GameState state) => _p.GetPlayerView(state, Black).Deserialize<ReversiView>(Json)!;

    /// <summary>Plays a real game to the end: the current mover takes the first legal cell it finds.</summary>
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
                        result = _p.ApplyTurn(state, Move(r, c), mover);
                    }
                    catch (DomainException)
                    {
                        continue; // illegal here; try the next cell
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
                throw new InvalidOperationException("the mover had no legal move but the game had not finished");
            }
        }

        throw new InvalidOperationException("the reversi game did not terminate");
    }

    [Test]
    public void CreateConfig_keepsTheProposedSize_orTakesTheDefault()
    {
        _p.CreateConfig(J(new ReversiConfig(6)), [Black, White]).Deserialize<ReversiConfig>(Json)
            .Should().Be(new ReversiConfig(6));
        _p.CreateConfig(EmptyJson.Object, [Black, White]).Deserialize<ReversiConfig>(Json)
            .Should().Be(new ReversiConfig(ReversiProcessor.DefaultSize));
    }

    [TestCase(2)]
    [TestCase(7)]
    [TestCase(18)]
    [TestCase(-8)]
    public void CreateConfig_aSizeTheGameCannotBePlayedOn_isRefusedAtOnce(int size)
    {
        var act = () => _p.CreateConfig(J(new ReversiConfig(size)), [Black, White]);

        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(ReversiErrors.InvalidConfig);
    }

    [Test]
    public void CreateConfig_optionsThatCannotBeRead_areRefused_notReplacedByTheDefault()
    {
        var act = () => _p.CreateConfig(JsonSerializer.SerializeToElement(new { boardSize = "large" }), [Black, White]);

        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(ReversiErrors.InvalidConfig);
    }

    [Test]
    public void FreshBoard_hasFourCentreDiscs_twoEach()
    {
        var view = ViewOf(Fresh(8));

        view.Size.Should().Be(8);
        view.Cells.Count(c => c == "B").Should().Be(2, "two black starting discs");
        view.Cells.Count(c => c == "W").Should().Be(2, "two white starting discs");
        // Standard start: (3,3)=W (3,4)=B (4,3)=B (4,4)=W, row-major on an 8-wide board.
        view.Cells[3 * 8 + 3].Should().Be("W");
        view.Cells[3 * 8 + 4].Should().Be("B");
    }

    [Test]
    public void LegalOpeningMove_flipsBracketedDisc_andPassesToWhite()
    {
        // Standard 8x8 start: (3,3)=W (4,4)=W (3,4)=B (4,3)=B. Black at (2,3) brackets (3,3) with (4,3).
        var start = Fresh(8);
        var result = _p.ApplyTurn(start, Move(2, 3), Black);

        result.IsFinished.Should().BeFalse();
        result.NextTurnParticipantId.Should().Be(White, "White has legal replies");
        var view = ViewOf(start with { BoardState = result.NewBoardState });
        view.Cells.Count(c => c == "B").Should().Be(4, "placed one black disc and flipped one white");
        view.Cells[3 * 8 + 3].Should().Be("B", "the bracketed white disc at (3,3) flipped");
    }

    [Test]
    public void IllegalMove_thatFlipsNothing_throws()
    {
        var act = () => _p.ApplyTurn(Fresh(8), Move(0, 0), Black);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(ReversiErrors.IllegalMove);
    }

    [Test]
    public void Move_withoutAnObjectPayload_throws()
    {
        var act = () => _p.ApplyTurn(Fresh(8), TurnAction.Move(null), Black);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(ReversiErrors.InvalidMove);
    }

    [Test]
    public void Move_withAFieldBeyondTheMoveContract_throws()
    {
        // (2,3) is a legal opening move for Black; only the extra field is wrong.
        var act = () => _p.ApplyTurn(Fresh(8), TurnAction.Move(J(new { row = 2, col = 3, note = "kept" })), Black);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(ReversiErrors.InvalidMove);
    }

    [Test]
    public void Move_missingACoordinate_throws_ratherThanTakingZero()
    {
        var act = () => _p.ApplyTurn(Fresh(8), TurnAction.Move(J(new { row = 2 })), Black);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(ReversiErrors.InvalidMove);
    }

    [Test]
    public void FullGame_fromFreshBoard_playsToATerminalOutcome()
    {
        // A real 4x4 game from the opening position, both sides playing legal moves until no one can.
        var result = PlayToEnd(Fresh(4), 4);

        result.IsFinished.Should().BeTrue();
        result.Outcome!.Kind.Should().BeOneOf(GameEndKind.Decided, GameEndKind.Draw);
        result.Outcome.Reason.Should().BeOneOf("MoreDiscs", "EqualDiscs");
        result.Outcome.Results.Should().OnlyContain(r => r.Standing != ParticipantStanding.Undecided);

        if (result.Outcome.Kind == GameEndKind.Decided)
        {
            result.Outcome.Results.Count(r => r.Standing == ParticipantStanding.Won).Should().Be(1);
            result.Outcome.Results.Count(r => r.Standing == ParticipantStanding.Lost).Should().Be(1);
        }
    }
}
