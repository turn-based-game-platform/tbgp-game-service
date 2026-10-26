using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Domain.Tests.Games;

[TestFixture]
public sealed class TicTacToeProcessorTests
{
    private static readonly Guid X = Guid.CreateVersion7(); // inviter, moves first
    private static readonly Guid O = Guid.CreateVersion7();
    private readonly TicTacToeProcessor _p = new();

    // Inputs are built from the typed wire contracts, never hand-written JSON.
    private static string J<T>(T value) => JsonSerializer.Serialize(value);

    private static GameState Fresh(int size = 3) =>
        new(Guid.CreateVersion7(), TicTacToeProcessor.GameTypeKey, [X, O], X, 0, "{}",
            J(new TicTacToeConfig(size, X, O)));

    /// <summary>Plays a real sequence of moves through the processor, threading the board state each turn.</summary>
    private TurnResult PlayMoves(GameState start, params (Guid Player, int Row, int Col)[] moves)
    {
        var state = start;
        TurnResult result = null!;
        for (var i = 0; i < moves.Length; i++)
        {
            var (player, row, col) = moves[i];
            result = _p.ApplyTurn(state, TurnAction.Move(J(new TicTacToeMove(row, col))), player);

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
        var afterX = _p.ApplyTurn(Fresh(), TurnAction.Move(J(new TicTacToeMove(0, 0))), X);
        var state = Fresh() with { BoardState = afterX.NewBoardState };

        var act = () => _p.ApplyTurn(state, TurnAction.Move(J(new TicTacToeMove(0, 0))), O);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be("TicTacToe.CellOccupied");
    }

    [Test]
    public void Move_withoutConfig_throws()
    {
        var state = new GameState(Guid.CreateVersion7(), TicTacToeProcessor.GameTypeKey, [X, O], X, 0, "{}", "{}");
        var act = () => _p.ApplyTurn(state, TurnAction.Move(J(new TicTacToeMove(0, 0))), X);
        act.Should().Throw<DomainException>().Which.ErrorCode.Should().Be("TicTacToe.MissingConfig");
    }
}
