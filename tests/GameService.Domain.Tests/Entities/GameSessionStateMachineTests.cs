using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Kernel.Serialization;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Events;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Domain.Tests.Entities;

[TestFixture]
public sealed class GameSessionStateMachineTests
{
    private static readonly Guid InviterId = Guid.CreateVersion7();
    private static readonly Guid InviteeId = Guid.CreateVersion7();
    private static readonly JsonSerializerOptions Json = PlatformJson.CreateDefault();
    private static readonly DateTime Now = new(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);
    private readonly StubGameProcessor _processor = new();

    private static GameSession NewSession(IGameProcessor processor) =>
        GameSession.CreateFromInvite(processor, Guid.CreateVersion7(), EmptyJson.Object, InviterId, InviteeId, Now);

    private GameSession NewStubSession() => NewSession(_processor);

    [Test]
    public void CreateFromInvite_ShouldStartInProgress_WithInviterFirst()
    {
        var session = NewStubSession();

        session.Status.Should().Be(GameSessionStatus.InProgress);
        session.GameType.Should().Be(StubGameProcessor.GameTypeKey, "the game type comes from the processor");
        session.CurrentTurnParticipantId.Should().Be(InviterId);
        session.Participants.Should().HaveCount(2);
        session.CurrentStepNumber.Should().Be(0);
    }

    [Test]
    public void CreateFromInvite_ForAGameWithSetup_ShouldStayInSetup_AndNotStart()
    {
        var session = NewSession(new BattleshipProcessor(Json));

        session.Status.Should().Be(GameSessionStatus.Setup, "the processor declares a setup phase");
        session.CurrentTurnParticipantId.Should().BeNull();
        session.DomainEvents.OfType<GameSessionStartedDomainEvent>().Should().BeEmpty();
    }

    [Test]
    public void CreateFromInvite_ShouldLetTheProcessorBuildTheConfig_FromTheProposalAndSeats()
    {
        var proposal = JsonSerializer.SerializeToElement(new TicTacToeProposal(4), Json);

        var session = GameSession.CreateFromInvite(
            new TicTacToeProcessor(Json), Guid.CreateVersion7(), proposal, InviterId, InviteeId, Now);

        var config = session.ConfigJson.Deserialize<TicTacToeConfig>(Json)!;
        config.Should().Be(new TicTacToeConfig(4, InviterId, InviteeId), "the inviter (first seat) plays X");
    }

    [Test]
    public void CreateFromInvite_WhoseInviterIsItsInvitee_ShouldBeRefused_NotSeatOnePlayerTwice()
    {
        var act = () => GameSession.CreateFromInvite(_processor, Guid.CreateVersion7(), EmptyJson.Object, InviterId, InviterId, Now);

        var refusal = act.Should().Throw<DomainException>().Which;
        refusal.ErrorCode.Should().Be(ProposalErrors.PlayerSeatedTwice);
        refusal.Kind.Should().Be(DomainErrorKind.Validation);
    }

    [Test]
    public void Start_ShouldRaiseStartedEvent_WithEachPlayersOwnView()
    {
        var session = NewSession(new ViewingStubProcessor());

        var evt = session.DomainEvents.OfType<GameSessionStartedDomainEvent>().Single();
        evt.GameType.Should().Be("viewing-stub");
        evt.FirstTurnParticipantId.Should().Be(InviterId);
        evt.Views.Should().HaveCount(2);
        evt.Views.Should().ContainSingle(v => v.PlayerId == InviterId)
            .Which.View.GetProperty("viewer").GetGuid().Should().Be(InviterId);
        evt.Views.Should().ContainSingle(v => v.PlayerId == InviteeId)
            .Which.View.GetProperty("viewer").GetGuid().Should().Be(InviteeId);
    }

    [Test]
    public void EndTurn_ShouldSwitchToNextParticipant_RoundRobin()
    {
        var session = NewStubSession();

        var result = session.MakeTurn(_processor, InviterId, TurnAction.EndTurn, Now);

        result.IsSuccess.Should().BeTrue();
        session.CurrentTurnParticipantId.Should().Be(InviteeId);
        session.CurrentStepNumber.Should().Be(1);
    }

    [Test]
    public void EndTurn_ShouldWrapBackToFirstParticipant()
    {
        var session = NewStubSession();

        session.MakeTurn(_processor, InviterId, TurnAction.EndTurn, Now);
        session.MakeTurn(_processor, InviteeId, TurnAction.EndTurn, Now);

        session.CurrentTurnParticipantId.Should().Be(InviterId);
        session.CurrentStepNumber.Should().Be(2);
    }

    [Test]
    public void MakeTurn_ShouldRaiseTurnMadeEvent_WithPerPlayerViews()
    {
        var session = NewSession(new ViewingStubProcessor());

        session.MakeTurn(new ViewingStubProcessor(), InviterId, TurnAction.EndTurn, Now);

        var evt = session.DomainEvents.OfType<GameTurnMadeDomainEvent>().Single();
        evt.GameType.Should().Be("viewing-stub");
        evt.ActedByParticipantId.Should().Be(InviterId);
        evt.NextTurnParticipantId.Should().Be(InviteeId);
        // One slice per participant, each projected for THAT player (the anti-cheat boundary: the
        // aggregate asks the processor for each participant's own view, never a shared one).
        evt.Views.Should().HaveCount(2);
        evt.Views.Should().ContainSingle(v => v.PlayerId == InviterId)
            .Which.View.GetProperty("viewer").GetGuid().Should().Be(InviterId);
        evt.Views.Should().ContainSingle(v => v.PlayerId == InviteeId)
            .Which.View.GetProperty("viewer").GetGuid().Should().Be(InviteeId);
    }

    [Test]
    public void MakeTurn_OnFinishingMove_ShouldStillCarryPerPlayerViews()
    {
        var session = NewSession(new WinningStubProcessor(InviterId));

        session.MakeTurn(new WinningStubProcessor(InviterId), InviterId, TurnAction.Finish, Now);

        var evt = session.DomainEvents.OfType<GameTurnMadeDomainEvent>().Single();
        evt.Views.Should().HaveCount(2);
        evt.Views.Select(v => v.PlayerId).Should().BeEquivalentTo(new[] { InviterId, InviteeId });
    }

    [Test]
    public void MakeTurn_ShouldJournalTheResultingBoard_AndWhoseTurnIsNext()
    {
        var counter = new CountingProcessor();
        var session = NewSession(counter);

        session.MakeTurn(counter, InviterId, TurnAction.EndTurn, Now);

        var entry = session.TurnHistory.Single();
        entry.StepNumber.Should().Be(1);
        entry.BoardStateAfter.GetProperty("turns").GetInt32().Should().Be(1);
        entry.NextTurnParticipantId.Should().Be(InviteeId);
    }

    [Test]
    public void MakeTurn_ShouldJournalTheMove_AsTheProcessorReadIt_NotAsItCame()
    {
        var processor = new TicTacToeProcessor(Json);
        var session = NewSession(processor);
        // The processor reads names whatever their case; what it journals is its own contract.
        var sent = JsonDocument.Parse("""{"ROW":1,"COL":1}""").RootElement;

        session.MakeTurn(processor, InviterId, TurnAction.Move(sent), Now).IsSuccess.Should().BeTrue();

        session.TurnHistory.Single().ActionPayload!.Value.GetRawText()
            .Should().Be(JsonSerializer.SerializeToElement(new TicTacToeMove(1, 1), Json).GetRawText());
    }

    [Test]
    public void MakeTurn_AMoveInTheStubGame_ShouldBeRefused_AndJournalNothing()
    {
        var session = NewStubSession();
        var move = TurnAction.Move(JsonSerializer.SerializeToElement(new { anything = "kept" }, Json));

        var result = session.MakeTurn(_processor, InviterId, move, Now);

        result.IsSuccess.Should().BeFalse("the stub game has no moves, only EndTurn and Finish");
        result.Errors[0].Code.Should().Be(StubErrors.InvalidAction);
        session.CurrentStepNumber.Should().Be(0);
        session.TurnHistory.Should().BeEmpty();
    }

    [TestCase(DomainErrorKind.Validation)]
    [TestCase(DomainErrorKind.Conflict)]
    public void MakeTurn_ShouldAnswerWithTheKindTheProcessorRefusedWith(DomainErrorKind kind)
    {
        var processor = new RefusingProcessor(kind, requiresSetup: false);
        var session = NewSession(processor);

        var result = session.MakeTurn(processor, InviterId, TurnAction.EndTurn, Now);

        result.Errors.Should().ContainSingle()
            .Which.Should().Match<Error>(e => e.Code == RefusingProcessor.Code && e.Kind == kind,
                "an illegal move is the game's 422, a state it cannot take a turn in its 409");
    }

    [TestCase(DomainErrorKind.Validation)]
    [TestCase(DomainErrorKind.Conflict)]
    public void SubmitSetup_ShouldAnswerWithTheKindTheProcessorRefusedWith(DomainErrorKind kind)
    {
        var processor = new RefusingProcessor(kind, requiresSetup: true);
        var session = NewSession(processor);

        var result = session.SubmitSetup(processor, InviterId, EmptyJson.Object, Now);

        result.Errors.Should().ContainSingle()
            .Which.Should().Match<Error>(e => e.Code == RefusingProcessor.Code && e.Kind == kind);
    }

    [Test]
    public void SubmitSetup_ByTheLastPlayer_ShouldStartTheGame_RaisingTheStartedEventOnce_WithEachPlayersView()
    {
        var processor = new SettingUpStubProcessor();
        var session = NewSession(processor);

        session.SubmitSetup(processor, InviterId, EmptyJson.Object, Now).IsSuccess.Should().BeTrue();
        session.Status.Should().Be(GameSessionStatus.Setup, "one player is still setting up");
        session.DomainEvents.OfType<GameSessionStartedDomainEvent>().Should().BeEmpty();

        session.SubmitSetup(processor, InviteeId, EmptyJson.Object, Now).IsSuccess.Should().BeTrue();

        session.Status.Should().Be(GameSessionStatus.InProgress);
        var started = session.DomainEvents.OfType<GameSessionStartedDomainEvent>().Should().ContainSingle().Subject;
        started.Views.Select(view => view.PlayerId).Should().BeEquivalentTo([InviterId, InviteeId]);
        started.Views.Should().OnlyContain(view => view.View.GetProperty("viewer").GetGuid() == view.PlayerId);
    }

    // The aggregate answers a stranger as the handlers do: someone else's session is one it has not found.
    [Test]
    public void SubmitSetup_ByAStranger_ShouldBeTheSessionsNotFound()
    {
        var processor = new RefusingProcessor(DomainErrorKind.Validation, requiresSetup: true);
        var session = NewSession(processor);

        var result = session.SubmitSetup(processor, Guid.CreateVersion7(), EmptyJson.Object, Now);

        result.Errors.Should().ContainSingle().Which.Should().Match<Error>(e =>
            e.Code == DomainErrors.GameSession.NotFoundCode && e.Kind == DomainErrorKind.NotFound);
    }

    // A setup belongs to the setup phase alone: once the game is under way, a player's setup is refused, not applied.
    [Test]
    public void SubmitSetup_OnAGameUnderWay_ShouldBeNotInSetup()
    {
        var session = NewStubSession();

        var result = session.SubmitSetup(_processor, InviterId, EmptyJson.Object, Now);

        result.Errors.Should().ContainSingle().Which.Should().Match<Error>(e =>
            e.Code == DomainErrors.GameSession.NotInSetupCode && e.Kind == DomainErrorKind.Conflict);
        session.Status.Should().Be(GameSessionStatus.InProgress);
    }

    [Test]
    public void MakeTurn_NotYourTurn_ShouldFail()
    {
        var session = NewStubSession();

        var result = session.MakeTurn(_processor, InviteeId, TurnAction.EndTurn, Now);

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be(DomainErrors.GameSession.NotYourTurnCode);
    }

    [Test]
    public void Finish_ShouldTransitionToFinished()
    {
        var session = NewStubSession();

        var result = session.MakeTurn(_processor, InviterId, TurnAction.Finish, Now);

        result.IsSuccess.Should().BeTrue();
        session.Status.Should().Be(GameSessionStatus.Finished);
        session.FinishedAtUtc.Should().NotBeNull();
    }

    [Test]
    public void MakeTurn_WhenProcessorReturnsWinner_ShouldRecordDecidedOutcome()
    {
        var session = NewSession(new WinningStubProcessor(InviterId));

        var result = session.MakeTurn(new WinningStubProcessor(InviterId), InviterId, TurnAction.Finish, Now);

        result.IsSuccess.Should().BeTrue();
        session.Status.Should().Be(GameSessionStatus.Finished);
        session.EndKind.Should().Be(GameEndKind.Decided);
        var winner = session.Participants.Single(p => p.PlayerId == InviterId);
        winner.Standing.Should().Be(ParticipantStanding.Won);
        winner.Rank.Should().Be(1);
        session.Participants.Single(p => p.PlayerId == InviteeId).Standing.Should().Be(ParticipantStanding.Lost);
    }

    [Test]
    public void StubFinish_ShouldRecordAbortedOutcome()
    {
        var session = NewStubSession();

        session.MakeTurn(_processor, InviterId, TurnAction.Finish, Now);

        session.EndKind.Should().Be(GameEndKind.Aborted);
        session.Participants.Should().OnlyContain(p => p.Standing == ParticipantStanding.Undecided);
    }

    [Test]
    public void ForceFinish_WithoutOutcome_ShouldRecordAborted()
    {
        var session = NewStubSession();

        session.ForceFinish(Guid.CreateVersion7(), Now);

        session.Status.Should().Be(GameSessionStatus.Finished);
        session.EndKind.Should().Be(GameEndKind.Aborted);
        session.EndReason.Should().Be("AdminForceFinish");
    }

    [Test]
    public void ForceFinish_WithExplicitDraw_ShouldRecordDraw()
    {
        var session = NewStubSession();

        session.ForceFinish(Guid.CreateVersion7(), Now, GameOutcome.Draw([InviterId, InviteeId], AdminEndReasons.Draw));

        session.EndKind.Should().Be(GameEndKind.Draw);
        session.Participants.Should().OnlyContain(p => p.Standing == ParticipantStanding.Drew);
    }

    [Test]
    public void ForceFinish_WithAnOutcomeAwardingAStranger_ShouldFail_AndLeaveTheGameInProgress()
    {
        var session = NewStubSession();
        var stranger = Guid.CreateVersion7();

        var result = session.ForceFinish(Guid.CreateVersion7(), Now,
            GameOutcome.SingleWinner(stranger, [InviterId, InviteeId], AdminEndReasons.Award));

        result.IsSuccess.Should().BeFalse();
        result.Errors.Should().ContainSingle(e => e.Code == DomainErrors.GameSession.InvalidOutcomeCode);
        session.Status.Should().Be(GameSessionStatus.InProgress);
        session.EndKind.Should().BeNull();
    }

    [Test]
    public void ForceFinish_WithAnOutcomeLeavingAParticipantOut_ShouldFail()
    {
        var session = NewStubSession();

        var result = session.ForceFinish(Guid.CreateVersion7(), Now, GameOutcome.Draw([InviterId], AdminEndReasons.Draw));

        result.IsSuccess.Should().BeFalse();
        result.Errors.Should().ContainSingle(e => e.Code == DomainErrors.GameSession.InvalidOutcomeCode);
        session.Status.Should().Be(GameSessionStatus.InProgress);
    }

    [Test]
    public void MakeTurn_AfterFinish_ShouldFail()
    {
        var session = NewStubSession();
        session.MakeTurn(_processor, InviterId, TurnAction.Finish, Now);

        var result = session.MakeTurn(_processor, InviteeId, TurnAction.EndTurn, Now);

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be(DomainErrors.GameSession.NotInProgressCode);
    }

    [Test]
    public void ForceFinish_ShouldTransitionToFinished()
    {
        var session = NewStubSession();

        var result = session.ForceFinish(Guid.CreateVersion7(), Now);

        result.IsSuccess.Should().BeTrue();
        session.Status.Should().Be(GameSessionStatus.Finished);
    }

    [Test]
    public void RollbackTo_ShouldRestoreStep_AndMarkSuperseded()
    {
        var session = NewStubSession();
        session.MakeTurn(_processor, InviterId, TurnAction.EndTurn, Now); // step 1
        session.MakeTurn(_processor, InviteeId, TurnAction.EndTurn, Now); // step 2

        var result = session.RollbackTo(_processor, 1, Now);

        result.IsSuccess.Should().BeTrue();
        session.CurrentStepNumber.Should().Be(1);
        session.TurnHistory.Where(t => t.StepNumber > 1).Should().OnlyContain(t => t.IsSuperseded);
    }

    [Test]
    public void RollbackTo_ShouldHandTheTurnToThePlayerDueAfterThatStep_NotToTheOneWhoActed()
    {
        var session = NewStubSession();
        session.MakeTurn(_processor, InviterId, TurnAction.EndTurn, Now); // step 1 → invitee's turn
        session.MakeTurn(_processor, InviteeId, TurnAction.EndTurn, Now); // step 2 → inviter's turn

        session.RollbackTo(_processor, 1, Now);

        session.CurrentTurnParticipantId.Should().Be(InviteeId,
            "after step 1 it was the invitee's turn — the inviter must not move twice");
    }

    [Test]
    public void RollbackTo_ShouldRestoreTheBoardAsItStoodAfterThatStep()
    {
        var counter = new CountingProcessor();
        var session = NewSession(counter);
        session.MakeTurn(counter, InviterId, TurnAction.EndTurn, Now); // board: turns=1
        session.MakeTurn(counter, InviteeId, TurnAction.EndTurn, Now); // board: turns=2
        session.MakeTurn(counter, InviterId, TurnAction.EndTurn, Now); // board: turns=3

        session.RollbackTo(counter, 1, Now);

        session.BoardState.GetProperty("turns").GetInt32().Should().Be(1);
    }

    [Test]
    public void RollbackTo_StepZero_ShouldRestoreTheBoardPlayBeganFrom()
    {
        var counter = new CountingProcessor();
        var session = NewSession(counter);
        session.MakeTurn(counter, InviterId, TurnAction.EndTurn, Now);
        session.MakeTurn(counter, InviteeId, TurnAction.EndTurn, Now);

        session.RollbackTo(counter, 0, Now);

        session.BoardState.IsEmptyJson().Should().BeTrue("no turn had been played at step 0");
        session.CurrentTurnParticipantId.Should().Be(InviterId, "the first seat moves first");
    }

    [Test]
    public void RollbackTo_OfAFinishedGame_ShouldReopenIt_AndClearItsOutcome()
    {
        var session = NewSession(new WinningStubProcessor(InviterId, finishOnStep: 2));
        var processor = new WinningStubProcessor(InviterId, finishOnStep: 2);
        session.MakeTurn(processor, InviterId, TurnAction.EndTurn, Now); // step 1
        session.MakeTurn(processor, InviteeId, TurnAction.EndTurn, Now); // step 2 — finishes, inviter wins
        session.Status.Should().Be(GameSessionStatus.Finished);

        session.RollbackTo(processor, 1, Now);

        session.Status.Should().Be(GameSessionStatus.InProgress);
        session.FinishedAtUtc.Should().BeNull();
        session.EndKind.Should().BeNull("the outcome no longer holds once the game is re-opened");
        session.EndReason.Should().BeNull();
        session.Participants.Should().OnlyContain(p =>
            p.Standing == ParticipantStanding.Undecided && p.Rank == null && p.Score == null);
    }

    [Test]
    public void RollbackTo_ShouldRaiseRolledBackEvent_WithEachPlayersOwnView()
    {
        var viewing = new ViewingStubProcessor();
        var session = NewSession(viewing);
        session.MakeTurn(viewing, InviterId, TurnAction.EndTurn, Now);
        session.MakeTurn(viewing, InviteeId, TurnAction.EndTurn, Now);

        session.RollbackTo(viewing, 1, Now);

        var evt = session.DomainEvents.OfType<GameSessionRolledBackDomainEvent>().Single();
        evt.StepNumber.Should().Be(1);
        evt.CurrentTurnParticipantId.Should().Be(InviteeId);
        evt.Views.Should().HaveCount(2);
        evt.Views.Should().ContainSingle(v => v.PlayerId == InviteeId)
            .Which.View.GetProperty("viewer").GetGuid().Should().Be(InviteeId);
    }

    [Test]
    public void RollbackTo_WithoutTheJournalLoaded_ShouldRefuse_RatherThanCorruptTheGame()
    {
        var session = NewStubSession();
        session.MakeTurn(_processor, InviterId, TurnAction.EndTurn, Now);
        session.MakeTurn(_processor, InviteeId, TurnAction.EndTurn, Now);
        session.LoadJournal([], []); // as if loaded from the DB without its journal

        var act = () => session.RollbackTo(_processor, 1, Now);

        act.Should().Throw<InvalidOperationException>();
    }

    [Test]
    public void RollbackTo_InvalidStep_ShouldFail()
    {
        var session = NewStubSession();

        var result = session.RollbackTo(_processor, 5, Now);

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be(DomainErrors.GameSession.InvalidTargetStepCode);
    }

    /// <summary>Processor that never finishes and returns a per-player view tagged with the target id.</summary>
    private sealed class ViewingStubProcessor : IGameProcessor
    {
        public string GameType => "viewing-stub";
        public bool RequiresSetup => false;
        public JsonElement CreateConfig(JsonElement proposedConfig, IReadOnlyList<Guid> participantIds) => EmptyJson.Object;
        public SetupResult ApplySetup(GameState state, JsonElement setup, Guid playerId) => throw new NotSupportedException();
        public JsonElement GetPlayerView(GameState state, Guid targetPlayerId) =>
            JsonSerializer.SerializeToElement(new { viewer = targetPlayerId });

        public TurnResult ApplyTurn(GameState state, TurnAction action, Guid playerId) =>
            new(NextOf(state, playerId), IsFinished: false, NewBoardState: state.BoardState, Move: null);
    }

    /// <summary>Processor whose board counts the turns played — makes a restored board observable.</summary>
    private sealed class CountingProcessor : IGameProcessor
    {
        public string GameType => "counting-stub";
        public bool RequiresSetup => false;
        public JsonElement CreateConfig(JsonElement proposedConfig, IReadOnlyList<Guid> participantIds) => EmptyJson.Object;
        public SetupResult ApplySetup(GameState state, JsonElement setup, Guid playerId) => throw new NotSupportedException();
        public JsonElement GetPlayerView(GameState state, Guid targetPlayerId) => state.BoardState;

        public TurnResult ApplyTurn(GameState state, TurnAction action, Guid playerId)
        {
            var turns = state.BoardState.IsEmptyJson() ? 0 : state.BoardState.GetProperty("turns").GetInt32();
            return new(NextOf(state, playerId), IsFinished: false,
                NewBoardState: JsonSerializer.SerializeToElement(new { turns = turns + 1 }), Move: null);
        }
    }

    /// <summary>Processor that declares a single winner on the given step (on any action by default).</summary>
    private sealed class WinningStubProcessor(Guid winner, int finishOnStep = 1) : IGameProcessor
    {
        public string GameType => "winning-stub";
        public bool RequiresSetup => false;
        public JsonElement CreateConfig(JsonElement proposedConfig, IReadOnlyList<Guid> participantIds) => EmptyJson.Object;
        public SetupResult ApplySetup(GameState state, JsonElement setup, Guid playerId) => throw new NotSupportedException();
        public JsonElement GetPlayerView(GameState state, Guid targetPlayerId) => JsonSerializer.SerializeToElement(new { });

        public TurnResult ApplyTurn(GameState state, TurnAction action, Guid playerId) =>
            state.CurrentStepNumber + 1 >= finishOnStep
                ? new(winner, IsFinished: true, NewBoardState: state.BoardState, Move: null,
                    Outcome: GameOutcome.SingleWinner(winner, state.ParticipantIds.Where(p => p != winner)))
                : new(NextOf(state, playerId), IsFinished: false, NewBoardState: state.BoardState, Move: null);
    }

    /// <summary>
    /// Processor with a setup phase: its board lists the players who set up, and all are ready once every seat has; the
    /// view is tagged with its viewer.
    /// </summary>
    private sealed class SettingUpStubProcessor : IGameProcessor
    {
        public string GameType => "setting-up-stub";
        public bool RequiresSetup => true;
        public JsonElement CreateConfig(JsonElement proposedConfig, IReadOnlyList<Guid> participantIds) => EmptyJson.Object;
        public JsonElement GetPlayerView(GameState state, Guid targetPlayerId) =>
            JsonSerializer.SerializeToElement(new { viewer = targetPlayerId });

        public SetupResult ApplySetup(GameState state, JsonElement setup, Guid playerId)
        {
            var ready = state.BoardState.IsEmptyJson()
                ? []
                : state.BoardState.GetProperty("ready").EnumerateArray().Select(id => id.GetGuid()).ToList();
            ready.Add(playerId);
            return new(JsonSerializer.SerializeToElement(new { ready }), AllReady: state.ParticipantIds.All(ready.Contains));
        }

        public TurnResult ApplyTurn(GameState state, TurnAction action, Guid playerId) =>
            new(NextOf(state, playerId), IsFinished: false, NewBoardState: state.BoardState, Move: null);
    }

    /// <summary>Processor that refuses every turn and every setup with one code, of the kind it is given.</summary>
    private sealed class RefusingProcessor(DomainErrorKind kind, bool requiresSetup) : IGameProcessor
    {
        public const string Code = "Refusing.Refused";

        public string GameType => "refusing-stub";
        public bool RequiresSetup => requiresSetup;
        public JsonElement CreateConfig(JsonElement proposedConfig, IReadOnlyList<Guid> participantIds) => EmptyJson.Object;
        public SetupResult ApplySetup(GameState state, JsonElement setup, Guid playerId) => throw Refusal();
        public TurnResult ApplyTurn(GameState state, TurnAction action, Guid playerId) => throw Refusal();
        public JsonElement GetPlayerView(GameState state, Guid targetPlayerId) => EmptyJson.Object;

        private DomainException Refusal() => new(Code, "Refused.", kind: kind);
    }

    private static Guid NextOf(GameState state, Guid playerId)
    {
        var ids = state.ParticipantIds;
        return ids[(ids.ToList().IndexOf(playerId) + 1) % ids.Count];
    }
}
