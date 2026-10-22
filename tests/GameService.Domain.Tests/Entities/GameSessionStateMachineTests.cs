using FluentAssertions;
using NUnit.Framework;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Domain.Tests.Entities;

[TestFixture]
public sealed class GameSessionStateMachineTests
{
    private static readonly Guid InviterId = Guid.CreateVersion7();
    private static readonly Guid InviteeId = Guid.CreateVersion7();
    private readonly StubGameProcessor _processor = new();

    [Test]
    public void CreateFromInvite_ShouldStartInProgress_WithInviterFirst()
    {
        var session = GameSession.CreateFromInvite(Guid.CreateVersion7(), StubGameProcessor.GameTypeKey, "{}", InviterId, InviteeId);

        session.Status.Should().Be(GameSessionStatus.InProgress);
        session.CurrentTurnParticipantId.Should().Be(InviterId);
        session.Participants.Should().HaveCount(2);
        session.CurrentStepNumber.Should().Be(0);
    }

    [Test]
    public void EndTurn_ShouldSwitchToNextParticipant_RoundRobin()
    {
        var session = GameSession.CreateFromInvite(Guid.CreateVersion7(), StubGameProcessor.GameTypeKey, "{}", InviterId, InviteeId);

        var result = session.MakeTurn(_processor, InviterId, TurnAction.EndTurn);

        result.IsSuccess.Should().BeTrue();
        session.CurrentTurnParticipantId.Should().Be(InviteeId);
        session.CurrentStepNumber.Should().Be(1);
    }

    [Test]
    public void EndTurn_ShouldWrapBackToFirstParticipant()
    {
        var session = GameSession.CreateFromInvite(Guid.CreateVersion7(), StubGameProcessor.GameTypeKey, "{}", InviterId, InviteeId);

        session.MakeTurn(_processor, InviterId, TurnAction.EndTurn);
        session.MakeTurn(_processor, InviteeId, TurnAction.EndTurn);

        session.CurrentTurnParticipantId.Should().Be(InviterId);
        session.CurrentStepNumber.Should().Be(2);
    }

    [Test]
    public void MakeTurn_NotYourTurn_ShouldFail()
    {
        var session = GameSession.CreateFromInvite(Guid.CreateVersion7(), StubGameProcessor.GameTypeKey, "{}", InviterId, InviteeId);

        var result = session.MakeTurn(_processor, InviteeId, TurnAction.EndTurn);

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("GameSession.NotYourTurn");
    }

    [Test]
    public void Finish_ShouldTransitionToFinished()
    {
        var session = GameSession.CreateFromInvite(Guid.CreateVersion7(), StubGameProcessor.GameTypeKey, "{}", InviterId, InviteeId);

        var result = session.MakeTurn(_processor, InviterId, TurnAction.Finish);

        result.IsSuccess.Should().BeTrue();
        session.Status.Should().Be(GameSessionStatus.Finished);
        session.FinishedAtUtc.Should().NotBeNull();
    }

    [Test]
    public void MakeTurn_WhenProcessorReturnsWinner_ShouldPersistWinnerId()
    {
        var session = GameSession.CreateFromInvite(Guid.CreateVersion7(), "winning-stub", "{}", InviterId, InviteeId);

        var result = session.MakeTurn(new WinningStubProcessor(InviterId), InviterId, TurnAction.Finish);

        result.IsSuccess.Should().BeTrue();
        session.Status.Should().Be(GameSessionStatus.Finished);
        session.WinnerId.Should().Be(InviterId);
    }

    [Test]
    public void MakeTurn_AfterFinish_ShouldFail()
    {
        var session = GameSession.CreateFromInvite(Guid.CreateVersion7(), StubGameProcessor.GameTypeKey, "{}", InviterId, InviteeId);
        session.MakeTurn(_processor, InviterId, TurnAction.Finish);

        var result = session.MakeTurn(_processor, InviteeId, TurnAction.EndTurn);

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("GameSession.NotInProgress");
    }

    [Test]
    public void ForceFinish_ShouldTransitionToFinished()
    {
        var session = GameSession.CreateFromInvite(Guid.CreateVersion7(), StubGameProcessor.GameTypeKey, "{}", InviterId, InviteeId);

        var result = session.ForceFinish(Guid.CreateVersion7());

        result.IsSuccess.Should().BeTrue();
        session.Status.Should().Be(GameSessionStatus.Finished);
    }

    [Test]
    public void RollbackTo_ShouldRestoreStep_AndMarkSuperseded()
    {
        var session = GameSession.CreateFromInvite(Guid.CreateVersion7(), StubGameProcessor.GameTypeKey, "{}", InviterId, InviteeId);
        session.MakeTurn(_processor, InviterId, TurnAction.EndTurn); // step 1
        session.MakeTurn(_processor, InviteeId, TurnAction.EndTurn); // step 2

        var result = session.RollbackTo(1);

        result.IsSuccess.Should().BeTrue();
        session.CurrentStepNumber.Should().Be(1);
        session.TurnHistory.Where(t => t.StepNumber > 1).Should().OnlyContain(t => t.IsSuperseded);
    }

    [Test]
    public void RollbackTo_InvalidStep_ShouldFail()
    {
        var session = GameSession.CreateFromInvite(Guid.CreateVersion7(), StubGameProcessor.GameTypeKey, "{}", InviterId, InviteeId);

        var result = session.RollbackTo(5);

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("GameSession.InvalidTargetStep");
    }

    /// <summary>Processor that declares a winner and finishes on any action.</summary>
    private sealed class WinningStubProcessor(Guid winner) : IGameProcessor
    {
        public string GameType => "winning-stub";

        public TurnResult ApplyTurn(GameState state, TurnAction action, Guid playerId) =>
            new(playerId, IsFinished: true, NewBoardState: state.BoardState, WinnerId: winner);
    }
}
