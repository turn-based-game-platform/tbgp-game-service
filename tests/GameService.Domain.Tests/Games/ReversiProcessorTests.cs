using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Domain.Tests.Games;

[TestFixture]
public sealed class ReversiProcessorTests
{
    private static readonly Guid Black = Guid.CreateVersion7(); // participant[0] — moves first
    private static readonly Guid White = Guid.CreateVersion7();
    private readonly ReversiProcessor _p = new();

    // Inputs are built from the typed wire contracts, never hand-written JSON.
    private static string J<T>(T value) => JsonSerializer.Serialize(value);

    private static GameState Fresh(int size) =>
        new(Guid.CreateVersion7(), ReversiProcessor.GameTypeKey, [Black, White], Black, 0, "{}", J(new ReversiConfig(size)));

    private static int DiscCount(string boardJson, string disc) => boardJson.Split($"\"{disc}\"").Length - 1;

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
                        result = _p.ApplyTurn(state, TurnAction.Move(J(new ReversiMove(r, c))), mover);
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
    public void FreshBoard_hasFourCentreDiscs_twoEach()
    {
        var view = _p.GetPlayerView(Fresh(8), Black);

        DiscCount(view, "B").Should().Be(2, "two black starting discs");
        DiscCount(view, "W").Should().Be(2, "two white starting discs");
    }

    [Test]
    public void LegalOpeningMove_flipsBracketedDisc_andPassesToWhite()
    {
        // Standard 8x8 start: (3,3)=W (4,4)=W (3,4)=B (4,3)=B. Black at (2,3) brackets (3,3) with (4,3).
        var result = _p.ApplyTurn(Fresh(8), TurnAction.Move(J(new ReversiMove(2, 3))), Black);

        result.IsFinished.Should().BeFalse();
        result.NextTurnParticipantId.Should().Be(White, "White has legal replies");
        DiscCount(result.NewBoardState, "B").Should().Be(4, "placed one black disc and flipped one white");
    }

    [Test]
    public void IllegalMove_thatFlipsNothing_throws()
    {
        var act = () => _p.ApplyTurn(Fresh(8), TurnAction.Move(J(new ReversiMove(0, 0))), Black);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be("Reversi.IllegalMove");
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
