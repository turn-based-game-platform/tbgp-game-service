using System.Text.Json;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Domain;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Events;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Domain.Entities;

/// <summary>
/// The turn-based orchestrator aggregate. Owns session lifecycle (Setup → InProgress →
/// Finished), turn switching (as the processor decides), history journals and rollback.
/// Concrete game rules are delegated to an <see cref="IGameProcessor"/> — the
/// orchestrator knows nothing about a specific game's rules. Board and config are structured
/// JSON owned by the processor. Every change a player can see (start, turn, rollback) raises a
/// domain event carrying each participant's own view — the realtime per-player push.
/// </summary>
public sealed class GameSession : AggregateRoot<Guid>, IStatefulEntity, IAuditable
{
    /// <summary>The step a game stands at before its first turn — the earliest a rollback reaches.</summary>
    public const int StartStepNumber = 0;

    // In the order they were added or loaded — the database returns them by key. Where the order counts, read
    // Participants.
    private readonly List<GameSessionPlayer> _participants = [];
    private readonly List<TurnHistory> _turnHistory = [];
    private readonly List<SessionStateHistory> _stateHistory = [];

    public GameSessionOriginType OriginType { get; private set; }
    public Guid OriginId { get; private set; }
    public string GameType { get; private set; } = null!;
    public GameSessionStatus Status { get; private set; } = GameSessionStatus.Setup;
    public Guid? CurrentTurnParticipantId { get; private set; }
    public int CurrentStepNumber { get; private set; } = StartStepNumber;
    public JsonElement BoardState { get; private set; } = EmptyJson.Object;
    public JsonElement ConfigJson { get; private set; } = EmptyJson.Object;

    /// <summary>The board as play began (after any setup) — what a rollback to step 0 restores.</summary>
    public JsonElement StartBoardState { get; private set; } = EmptyJson.Object;

    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? FinishedAtUtc { get; private set; }

    /// <summary>How the game ended (set on finish). Null while not finished.</summary>
    public GameEndKind? EndKind { get; private set; }

    /// <summary>Open, game- or platform-specific reason code for the ending (display/history). Null otherwise.</summary>
    public string? EndReason { get; private set; }

    // IAuditable
    DateTime IAuditable.CreatedAtUtc { get => CreatedAtUtc; set => CreatedAtUtc = value; }
    public string? CreatedBy { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public string? UpdatedBy { get; set; }

    /// <summary>
    /// The seats in turn order — the first plays first. A game reads its players in this order (Reversi's first plays
    /// Black), so it is the same however the seats were loaded.
    /// </summary>
    public IReadOnlyList<GameSessionPlayer> Participants => [.. _participants.OrderBy(p => p.TurnOrder)];
    public IReadOnlyCollection<TurnHistory> TurnHistory => _turnHistory.AsReadOnly();
    public IReadOnlyCollection<SessionStateHistory> StateHistory => _stateHistory.AsReadOnly();

    private GameSession() { }

    private GameSession(
        Guid id, GameSessionOriginType originType, Guid originId, string gameType, JsonElement configJson, DateTime createdAtUtc)
        : base(id)
    {
        OriginType = originType;
        OriginId = originId;
        GameType = gameType;
        ConfigJson = configJson;
        CreatedAtUtc = createdAtUtc;
    }

    /// <summary>
    /// Creates a session from an accepted invite at <paramref name="createdAtUtc"/>: seats the inviter first and the
    /// invitee second, and lets the game's <paramref name="processor"/> build the creation config from the initiator's
    /// <paramref name="proposedConfig"/> and those seats. The game type and whether a setup phase is
    /// needed come from the processor itself, so they can never disagree with it. Games with a setup
    /// phase stay in Setup until all players submit a valid setup; others start immediately.
    /// Throws a <see cref="DomainException"/> (<see cref="DomainErrorKind.Validation"/>) when the inviter is the invitee
    /// (<see cref="ProposalErrors.PlayerSeatedTwice"/>) or the processor refuses the options.
    /// </summary>
    public static GameSession CreateFromInvite(
        IGameProcessor processor,
        Guid inviteId,
        JsonElement proposedConfig,
        Guid inviterId,
        Guid inviteeId,
        DateTime createdAtUtc)
    {
        // A player has one seat in a session: on both, they would play against themselves.
        if (inviterId == inviteeId)
        {
            throw new DomainException(ProposalErrors.PlayerSeatedTwice, "A player cannot take both seats of a game.",
                new Dictionary<string, object> { ["playerId"] = inviterId }, DomainErrorKind.Validation);
        }

        var config = processor.CreateConfig(proposedConfig, [inviterId, inviteeId]);
        var session = new GameSession(
            GuidV7.NewGuid(), GameSessionOriginType.Invite, inviteId, processor.GameType, config, createdAtUtc);
        session.AddParticipant(inviterId, 0);
        session.AddParticipant(inviteeId, 1);

        if (!processor.RequiresSetup)
        {
            session.Start(processor, createdAtUtc);
        }

        return session;
    }

    private void AddParticipant(Guid playerId, int turnOrder)
    {
        _participants.Add(GameSessionPlayer.Create(Id, playerId, turnOrder));
    }

    private void Start(IGameProcessor processor, DateTime nowUtc)
    {
        var from = Status;
        Status = GameSessionStatus.InProgress;
        CurrentTurnParticipantId = FirstInTurnOrder();
        StartBoardState = BoardState;
        _stateHistory.Add(SessionStateHistory.Record(
            Id, CurrentStepNumber, from, Status, SessionTransitionType.Normal, null, nowUtc));

        AddDomainEvent(new GameSessionStartedDomainEvent(
            Id, GameType, OriginType.ToString(), OriginId,
            Participants.Select(p => p.PlayerId).ToList(),
            CurrentTurnParticipantId.Value,
            ViewsFor(processor, CurrentTurnParticipantId.Value)));
    }

    /// <summary>
    /// Applies a turn action at <paramref name="nowUtc"/>. Delegates rule evaluation to the game processor, then
    /// advances the session: switches turn (as the processor decides) or finishes.
    /// </summary>
    public Result MakeTurn(IGameProcessor processor, Guid playerId, TurnAction action, DateTime nowUtc)
    {
        if (Status != GameSessionStatus.InProgress)
        {
            return DomainErrors.GameSession.NotInProgress(Id);
        }

        if (CurrentTurnParticipantId != playerId)
        {
            return DomainErrors.GameSession.NotYourTurn(Id, playerId);
        }

        TurnResult result;
        try
        {
            result = processor.ApplyTurn(BuildState(playerId), action, playerId);
        }
        catch (DomainException ex)
        {
            // The processor's refusal as it gave it: an illegal move is its 422, a state it cannot take a turn in its
            // 409. Its code + parameters go through so the frontend can localize with specifics.
            return Result.Failure(ProcessorRefusal(ex));
        }

        CurrentStepNumber += 1;
        BoardState = result.NewBoardState;

        if (result.IsFinished)
        {
            ApplyOutcome(result.Outcome ?? GameOutcome.Aborted(Participants.Select(p => p.PlayerId)));
            FinishInternal(playerId, SessionTransitionType.Normal, nowUtc);
        }
        else
        {
            CurrentTurnParticipantId = result.NextTurnParticipantId;
        }

        // Journal the turn with the board it produced and whose turn came next, so a rollback to this
        // step restores the game exactly as it stood right after it. The move is the processor's reading
        // of it, never the client's payload: what a client sent beyond the game's contract is not kept.
        _turnHistory.Add(Entities.TurnHistory.Record(
            Id, CurrentStepNumber, playerId, action.Type, result.Move, BoardState,
            result.IsFinished ? null : result.NextTurnParticipantId, nowUtc));

        // Realtime per-player push: each participant's own view of the resulting state (hidden info
        // stripped by the processor). Notification routes each one to its player.
        var nextTurn = CurrentTurnParticipantId ?? playerId;
        AddDomainEvent(new GameTurnMadeDomainEvent(
            Id, GameType, CurrentStepNumber, playerId, action.Type, nextTurn, ViewsFor(processor, nextTurn)));

        return Result.Success();
    }

    /// <summary>
    /// Submits one player's setup during the Setup phase. Delegates validation to the game processor;
    /// when the processor reports all setups complete, the game starts (Setup → InProgress) at <paramref name="nowUtc"/>.
    /// Valid only while the session is in Setup.
    /// </summary>
    public Result SubmitSetup(IGameProcessor processor, Guid playerId, JsonElement setup, DateTime nowUtc)
    {
        if (Status != GameSessionStatus.Setup)
        {
            return DomainErrors.GameSession.NotInSetup(Id);
        }

        // Someone else's session is one this player has not found: the same answer as the handlers give.
        if (!HasParticipant(playerId))
        {
            return DomainErrors.GameSession.NotFound(Id);
        }

        SetupResult result;
        try
        {
            result = processor.ApplySetup(BuildState(playerId), setup, playerId);
        }
        catch (DomainException ex)
        {
            // The processor's refusal as it gave it (an invalid setup is its 422), with its code + parameters.
            return Result.Failure(ProcessorRefusal(ex));
        }

        BoardState = result.NewBoardState;
        if (result.AllReady)
        {
            Start(processor, nowUtc);
        }

        return Result.Success();
    }

    /// <summary>
    /// Admin force-finish at <paramref name="nowUtc"/>. The admin may supply an explicit <paramref name="outcome"/>
    /// (award a win, declare a draw); when omitted the game is recorded as <see cref="GameEndKind.Aborted"/> (no
    /// result). A supplied outcome must name every participant exactly once — it comes from outside the
    /// game's rules, so it is checked here rather than trusted. The session always ends in status
    /// <c>Finished</c>; how it ended lives in the outcome.
    /// </summary>
    public Result ForceFinish(Guid adminId, DateTime nowUtc, GameOutcome? outcome = null)
    {
        if (Status != GameSessionStatus.InProgress)
        {
            return DomainErrors.GameSession.NotInProgress(Id);
        }

        if (outcome is not null && !NamesEachParticipantOnce(outcome))
        {
            return DomainErrors.GameSession.InvalidOutcome(Id);
        }

        ApplyOutcome(outcome ?? GameOutcome.Aborted(Participants.Select(p => p.PlayerId), AdminEndReasons.ForceFinish));
        FinishInternal(adminId, SessionTransitionType.ForceFinished, nowUtc);
        return Result.Success();
    }

    // Nobody left without a result, nobody from outside the session, nobody twice.
    private bool NamesEachParticipantOnce(GameOutcome outcome)
    {
        var named = outcome.Results.Select(r => r.PlayerId).ToList();
        return named.Count == _participants.Count
            && named.Distinct().Count() == named.Count
            && named.All(id => _participants.Any(p => p.PlayerId == id));
    }

    /// <summary>
    /// Rolls the session back to a target step at <paramref name="nowUtc"/>: restores the board and whose turn it is
    /// as they stood right after that step (step 0 = the position play began from), marks the later journal entries
    /// superseded, re-opens a finished game (clearing its outcome) and appends a RolledBackTo
    /// annotation. Needs the journal loaded (<see cref="LoadJournal"/>). Raises the per-player push.
    /// </summary>
    public Result RollbackTo(IGameProcessor processor, int targetStepNumber, DateTime nowUtc)
    {
        if (targetStepNumber < StartStepNumber || targetStepNumber >= CurrentStepNumber)
        {
            return DomainErrors.GameSession.InvalidTargetStep(Id, targetStepNumber);
        }

        var target = _turnHistory
            .Where(t => t.StepNumber == targetStepNumber && !t.IsSuperseded)
            .OrderBy(t => t.OccurredAtUtc)
            .LastOrDefault();

        if (targetStepNumber > StartStepNumber && target is null)
        {
            // The journal is the only record of a past board; rolling back without it would corrupt the game.
            throw new InvalidOperationException(
                $"Rollback of session {Id} needs its turn journal loaded (step {targetStepNumber} not found).");
        }

        var from = Status;
        CurrentStepNumber = targetStepNumber;
        BoardState = target?.BoardStateAfter ?? StartBoardState;
        CurrentTurnParticipantId = target?.NextTurnParticipantId ?? FirstInTurnOrder();

        // Mark all journal entries beyond the target step as superseded.
        foreach (var t in _turnHistory.Where(t => t.StepNumber > targetStepNumber))
        {
            t.MarkSuperseded();
        }

        foreach (var s in _stateHistory.Where(s => s.StepNumber > targetStepNumber))
        {
            s.MarkSuperseded();
        }

        // Re-open a finished session so play can continue from the target step; its outcome no longer holds.
        if (Status == GameSessionStatus.Finished)
        {
            Status = GameSessionStatus.InProgress;
            FinishedAtUtc = null;
            EndKind = null;
            EndReason = null;
            foreach (var participant in _participants)
            {
                participant.ClearResult();
            }
        }

        _stateHistory.Add(SessionStateHistory.Record(
            Id, CurrentStepNumber, from, Status, SessionTransitionType.RolledBackTo, null, nowUtc));

        AddDomainEvent(new GameSessionRolledBackDomainEvent(
            Id, GameType, CurrentStepNumber, CurrentTurnParticipantId.Value,
            ViewsFor(processor, CurrentTurnParticipantId.Value)));

        return Result.Success();
    }

    /// <summary>
    /// Hydrates the append-only journals, which are mapped apart from the aggregate (new entries are
    /// written by the state-history writer). Called by the repository only for journal-dependent
    /// operations (<see cref="RollbackTo"/>), right after loading.
    /// </summary>
    public void LoadJournal(IEnumerable<TurnHistory> turns, IEnumerable<SessionStateHistory> states)
    {
        _turnHistory.Clear();
        _turnHistory.AddRange(turns);
        _stateHistory.Clear();
        _stateHistory.AddRange(states);
    }

    /// <summary>Records the game outcome: session-level kind/reason + each participant's result slice.</summary>
    private void ApplyOutcome(GameOutcome outcome)
    {
        EndKind = outcome.Kind;
        EndReason = outcome.Reason;
        foreach (var r in outcome.Results)
        {
            var participant = _participants.FirstOrDefault(p => p.PlayerId == r.PlayerId);
            participant?.ApplyResult(r.Standing, r.Rank, r.Score);
        }
    }

    private void FinishInternal(Guid triggeredBy, SessionTransitionType transitionType, DateTime nowUtc)
    {
        var from = Status;
        Status = GameSessionStatus.Finished;
        FinishedAtUtc = nowUtc;
        _stateHistory.Add(SessionStateHistory.Record(
            Id, CurrentStepNumber, from, Status, transitionType, triggeredBy, nowUtc));

        AddDomainEvent(new GameSessionFinishedDomainEvent(
            Id,
            EndKind ?? GameEndKind.Aborted,
            EndReason,
            Participants.Select(p => new ParticipantResult(p.PlayerId, p.Standing, p.Rank, p.Score)).ToList()));
    }

    /// <summary>A processor's refusal as an error of the same code, parameters and kind (its kind is the answer).</summary>
    private static Error ProcessorRefusal(DomainException refusal)
        => new(refusal.ErrorCode, refusal.Message, refusal.Parameters, refusal.Kind);

    /// <summary>Builds the state snapshot handed to the processor, its players in turn order.</summary>
    private GameState BuildState(Guid currentTurn)
        => new(Id, GameType, Participants.Select(p => p.PlayerId).ToList(), currentTurn, CurrentStepNumber, BoardState, ConfigJson);

    /// <summary>Each participant's own view of the current state — the anti-cheat projection pushed to them.</summary>
    private List<ParticipantView> ViewsFor(IGameProcessor processor, Guid currentTurn)
    {
        var state = BuildState(currentTurn);
        return state.ParticipantIds.Select(id => new ParticipantView(id, processor.GetPlayerView(state, id))).ToList();
    }

    private Guid FirstInTurnOrder() => Participants[0].PlayerId;

    public bool HasParticipant(Guid playerId) => _participants.Any(p => p.PlayerId == playerId);
}
