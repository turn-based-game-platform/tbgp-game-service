using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Kernel.Serialization;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Domain.Tests.Games;

[TestFixture]
public sealed class TicTacToeProcessorTests
{
    private static readonly Guid X = Guid.CreateVersion7(); // inviter, moves first
    private static readonly Guid O = Guid.CreateVersion7();
    private static readonly JsonSerializerOptions Json = PlatformJson.CreateDefault();
    private readonly TicTacToeProcessor _p = new(Json);

    // Inputs are built from the typed wire contracts, never hand-written JSON.
    private static JsonElement J<T>(T value) => JsonSerializer.SerializeToElement(value, Json);

    private static GameState Fresh(int size = 3) =>
        new(Guid.CreateVersion7(), TicTacToeProcessor.GameTypeKey, [X, O], X, 0, EmptyJson.Object,
            J(new TicTacToeConfig(size, X, O)));

    private static TurnAction Move(int row, int col) => TurnAction.Move(J(new TicTacToeMove(row, col)));

    /// <summary>Plays a real sequence of moves through the processor, threading the board state each turn.</summary>
    private TurnResult PlayMoves(GameState start, params (Guid Player, int Row, int Col)[] moves)
    {
        var state = start;
        TurnResult result = null!;
        for (var i = 0; i < moves.Length; i++)
        {
            var (player, row, col) = moves[i];
            result = _p.ApplyTurn(state, Move(row, col), player);

            if (i < moves.Length - 1)
            {
                result.IsFinished.Should().BeFalse($"move #{i} ({row},{col}) must not finish the game");
                result.NextTurnParticipantId.Should().Be(moves[i + 1].Player, $"turn must pass to the next mover after move #{i}");
            }

            state = state with { BoardState = result.NewBoardState, CurrentTurnParticipantId = result.NextTurnParticipantId };
        }

        return result;
    }

    [Test]
    public void CreateConfig_seatsTheFirstPlayerAsX_andKeepsTheProposedSize()
    {
        var config = _p.CreateConfig(J(new TicTacToeProposal(4)), [X, O]).Deserialize<TicTacToeConfig>(Json);

        config.Should().Be(new TicTacToeConfig(4, X, O));
    }

    [Test]
    public void CreateConfig_withoutAProposal_takesTheDefaultSize()
    {
        var config = _p.CreateConfig(EmptyJson.Object, [X, O]).Deserialize<TicTacToeConfig>(Json)!;

        config.BoardSize.Should().Be(TicTacToeProcessor.DefaultBoardSize);
    }

    [TestCase(2)]
    [TestCase(11)]
    [TestCase(1000)]
    public void CreateConfig_aSizeTheGameIsNotPlayedOn_isRefused(int size)
    {
        // A board too small to be a game, or so large that every turn journals a huge board, is refused at creation.
        var act = () => _p.CreateConfig(J(new TicTacToeProposal(size)), [X, O]);

        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(TicTacToeErrors.InvalidConfig);
    }

    [TestCase(3)]
    [TestCase(10)]
    public void CreateConfig_aSizeWithinTheLimits_isKept(int size)
        => _p.CreateConfig(J(new TicTacToeProposal(size)), [X, O]).Deserialize<TicTacToeConfig>(Json)!.BoardSize.Should().Be(size);

    [Test]
    public void CreateConfig_aNegativeSize_isRefused_notReplacedByTheDefault()
    {
        var act = () => _p.CreateConfig(J(new TicTacToeProposal(-3)), [X, O]);

        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(TicTacToeErrors.InvalidConfig);
    }

    [Test]
    public void CreateConfig_optionsThatCannotBeRead_areRefused_notReplacedByTheDefault()
    {
        var act = () => _p.CreateConfig(JsonSerializer.SerializeToElement(new { boardSize = "large" }), [X, O]);

        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(TicTacToeErrors.InvalidConfig);
    }

    [Test]
    public void CreateConfig_forOtherThanTwoPlayers_throws()
    {
        var act = () => _p.CreateConfig(EmptyJson.Object, [X]);

        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(TicTacToeErrors.PlayerCount);
    }

    [Test]
    public void FullGame_XCompletesTopRow_isAWin()
    {
        // X: (0,0) (0,1) (0,2); O: (1,0) (1,1) in between. A full game from the empty board.
        var result = PlayMoves(Fresh(),
            (X, 0, 0), (O, 1, 0), (X, 0, 1), (O, 1, 1), (X, 0, 2));

        result.IsFinished.Should().BeTrue();
        result.Outcome!.Kind.Should().Be(GameEndKind.Decided);
        result.Outcome.Reason.Should().Be("ThreeInARow");
        result.Outcome.Results.Single(r => r.PlayerId == X).Standing.Should().Be(ParticipantStanding.Won);
        result.Outcome.Results.Single(r => r.PlayerId == O).Standing.Should().Be(ParticipantStanding.Lost);
    }

    [Test]
    public void FullGame_boardFills_withNoLine_isADraw()
    {
        // A real drawn game (X=A first), filling all nine cells with no three-in-a-row:
        //   X O X / X O O / O X X
        var result = PlayMoves(Fresh(),
            (X, 0, 0), (O, 0, 1), (X, 0, 2),
            (O, 1, 1), (X, 1, 0), (O, 1, 2),
            (X, 2, 1), (O, 2, 0), (X, 2, 2));

        result.IsFinished.Should().BeTrue();
        result.Outcome!.Kind.Should().Be(GameEndKind.Draw);
        result.Outcome.Reason.Should().Be("BoardFull");
        result.Outcome.Results.Should().OnlyContain(r => r.Standing == ParticipantStanding.Drew);
    }

    [Test]
    public void Move_onOccupiedCell_throws()
    {
        // X plays (0,0); O then tries the same cell in a real game.
        var afterX = _p.ApplyTurn(Fresh(), Move(0, 0), X);
        var state = Fresh() with { BoardState = afterX.NewBoardState };

        var act = () => _p.ApplyTurn(state, Move(0, 0), O);
        act.Should().Throw<DomainException>()
            .Which.Should().Match<DomainException>(e => e.ErrorCode == TicTacToeErrors.CellOccupied && e.Kind == DomainErrorKind.Validation,
                "a move the rules refuse is the game's 422");
    }

    [Test]
    public void Move_outsideTheBoard_isATypedError_notACrash()
    {
        var act = () => _p.ApplyTurn(Fresh(), Move(3, 0), X);

        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(TicTacToeErrors.OutOfBounds);
    }

    [Test]
    public void Move_withoutAnObjectPayload_throws()
    {
        var act = () => _p.ApplyTurn(Fresh(), TurnAction.Move(null), X);

        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(TicTacToeErrors.InvalidMove);
    }

    [Test]
    public void Move_withAFieldBeyondTheMoveContract_throws()
    {
        var act = () => _p.ApplyTurn(Fresh(), TurnAction.Move(J(new { row = 0, col = 0, note = "kept" })), X);

        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(TicTacToeErrors.InvalidMove);
    }

    [Test]
    public void Move_missingACoordinate_throws_ratherThanTakingZero()
    {
        var act = () => _p.ApplyTurn(Fresh(), TurnAction.Move(J(new { row = 1 })), X);

        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be(TicTacToeErrors.InvalidMove);
    }

    [Test]
    public void GetPlayerView_isTheFullBoard_inTheViewContract_forBothPlayers()
    {
        // X takes the centre; with no hidden information both players see the same typed board.
        var afterX = _p.ApplyTurn(Fresh(), Move(1, 1), X);
        var state = Fresh() with { BoardState = afterX.NewBoardState };

        var forX = _p.GetPlayerView(state, X).Deserialize<TicTacToeView>(Json)!;
        var forO = _p.GetPlayerView(state, O).Deserialize<TicTacToeView>(Json)!;

        forX.Size.Should().Be(3);
        forX.Cells.Should().HaveCount(9);
        forX.Cells[4].Should().Be("X", "the centre cell (row-major index 4) holds X's mark");
        forX.Cells.Where((_, i) => i != 4).Should().OnlyContain(c => c == null);
        forO.Should().BeEquivalentTo(forX, "Tic-Tac-Toe has no hidden information");
    }

    [Test]
    public void Move_withoutConfig_throws()
    {
        var state = new GameState(Guid.CreateVersion7(), TicTacToeProcessor.GameTypeKey, [X, O], X, 0, EmptyJson.Object, EmptyJson.Object);
        var act = () => _p.ApplyTurn(state, Move(0, 0), X);
        act.Should().Throw<DomainException>()
            .Which.Should().Match<DomainException>(e => e.ErrorCode == TicTacToeErrors.MissingConfig && e.Kind == DomainErrorKind.Conflict,
                "a session whose stored config cannot be read is a state the game cannot be played from (409)");
    }
}
