using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Domain;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.GameService.Domain.Errors;
using TurnBasedGame.GameService.Domain.Events;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Domain.Entities;

/// <summary>
/// The turn-based orchestrator aggregate. Owns session lifecycle (Setup → InProgress →
/// Finished/Aborted), round-robin turn switching, history journals and rollback.
/// Concrete game rules are delegated to an <see cref="IGameProcessor"/> — the
/// orchestrator knows nothing about a specific game's rules.
/// </summary>
public sealed class GameSession : AggregateRoot<Guid>, IStatefulEntity, IAuditable
{
    private readonly List<GameSessionPlayer> _participants = [];
    private readonly List<TurnHistory> _turnHistory = [];
    private readonly List<SessionStateHistory> _stateHistory = [];

    public GameSessionOriginType OriginType { get; private set; }
    public Guid OriginId { get; private set; }
    public string GameType { get; private set; } = null!;
    public GameSessionStatus Status { get; private set; } = GameSessionStatus.Setup;
    public Guid? CurrentTurnParticipantId { get; private set; }
    public int CurrentStepNumber { get; private set; }
    public string BoardState { get; private set; } = "{}";
    public string ConfigJson { get; private set; } = "{}";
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

    public IReadOnlyCollection<GameSessionPlayer> Participants => _participants.AsReadOnly();
    public IReadOnlyCollection<TurnHistory> TurnHistory => _turnHistory.AsReadOnly();
    public IReadOnlyCollection<SessionStateHistory> StateHistory => _stateHistory.AsReadOnly();

    private GameSession() { }

    private GameSession(Guid id, GameSessionOriginType originType, Guid originId, string gameType, string configJson) : base(id)
    {
        OriginType = originType;
        OriginId = originId;
        GameType = gameType;
        ConfigJson = configJson;
        CreatedAtUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// Creates a session from an accepted invite. Participants are registered and the
    /// session immediately starts (Setup → InProgress) since both players are known.
    /// </summary>
    public static GameSession CreateFromInvite(
        Guid inviteId,
        string gameType,
        string configJson,
        Guid inviterId,
        Guid inviteeId,
        bool requiresSetup = false)
    {
        var session = new GameSession(GuidV7.NewGuid(), GameSessionOriginType.Invite, inviteId, gameType, configJson);
        session.AddParticipant(inviterId, 0);
        session.AddParticipant(inviteeId, 1);

        // Games with a setup phase stay in Setup until all players submit a valid setup (then Start()).
        // Games without one start immediately.
        if (!requiresSetup)
        {
            session.Start();
        }

        return session;
    }

    private void AddParticipant(Guid playerId, int turnOrder)
    {
        _participants.Add(GameSessionPlayer.Create(Id, playerId, turnOrder));
    }

    private void Start()
    {
        var from = Status;
        Status = GameSessionStatus.InProgress;
        CurrentTurnParticipantId = _participants.OrderBy(p => p.TurnOrder).First().PlayerId;
        _stateHistory.Add(SessionStateHistory.Record(
            Id, CurrentStepNumber, from, Status, SessionTransitionType.Normal, null));

        AddDomainEvent(new GameSessionStartedDomainEvent(
            Id, OriginType.ToString(), OriginId,
            _participants.Select(p => p.PlayerId).ToList(),
            CurrentTurnParticipantId!.Value));
    }

    /// <summary>
    /// Applies a turn action. Delegates rule evaluation to the game processor, then
    /// advances the session: switches turn (round-robin) or finishes.
    /// </summary>
    public Result MakeTurn(IGameProcessor processor, Guid playerId, TurnAction action)
    {
        if (Status != GameSessionStatus.InProgress)
        {
            return DomainErrors.GameSession.NotInProgress(Id);
        }

        if (CurrentTurnParticipantId != playerId)
        {
            return DomainErrors.GameSession.NotYourTurn(Id, playerId);
        }

        var state = BuildState(playerId);

        TurnResult result;
        try
        {
            result = processor.ApplyTurn(state, action, playerId);
        }
        catch (DomainException ex)
        {
            // A processor rejects a well-formed but illegal move → Validation (422). Carry the
            // processor's code + parameters through so the frontend can localize with specifics.
            return Result.Failure(new Error(ex.ErrorCode, ex.Message, ex.Parameters, DomainErrorKind.Validation));
        }

        CurrentStepNumber += 1;
        BoardState = result.NewBoardState;
        _turnHistory.Add(Entities.TurnHistory.Record(Id, CurrentStepNumber, playerId, action));

        if (result.IsFinished)
        {
            ApplyOutcome(result.Outcome ?? GameOutcome.Aborted(_participants.Select(p => p.PlayerId)));
            FinishInternal(playerId, SessionTransitionType.Normal);
        }
        else
        {
            CurrentTurnParticipantId = result.NextTurnParticipantId;
        }

        AddDomainEvent(new GameTurnMadeDomainEvent(
            Id, CurrentStepNumber, playerId, action.Type,
            CurrentTurnParticipantId ?? playerId));

        return Result.Success();
    }

    /// <summary>
    /// Submits one player's setup during the Setup phase. Delegates validation to the game processor;
    /// when the processor reports all setups complete, the game starts (Setup → InProgress). Valid only
    /// while the session is in Setup.
    /// </summary>
    public Result SubmitSetup(IGameProcessor processor, Guid playerId, string setupJson)
    {
        if (Status != GameSessionStatus.Setup)
        {
            return DomainErrors.GameSession.NotInSetup(Id);
        }

        if (!HasParticipant(playerId))
        {
            return DomainErrors.GameSession.NotParticipant(Id, playerId);
        }

        SetupResult setup;
        try
        {
            setup = processor.ApplySetup(BuildState(playerId), setupJson, playerId);
        }
        catch (DomainException ex)
        {
            // A processor rejects an invalid setup → Validation (422). Carry the processor's code +
            // parameters through so the frontend can localize with specifics.
            return Result.Failure(new Error(ex.ErrorCode, ex.Message, ex.Parameters, DomainErrorKind.Validation));
        }

        BoardState = setup.NewBoardState;
        if (setup.AllReady)
        {
            Start();
        }

        return Result.Success();
    }

    /// <summary>Builds the opaque state snapshot handed to the processor.</summary>
    private GameState BuildState(Guid currentTurn)
        => new(Id, GameType, _participants.Select(p => p.PlayerId).ToList(), currentTurn, CurrentStepNumber, BoardState, ConfigJson);

    /// <summary>
    /// Admin force-finish. The admin may supply an explicit <paramref name="outcome"/> (award a win,
    /// declare a draw); when omitted the game is recorded as <see cref="GameEndKind.Aborted"/> (no
    /// result). The session always ends in status <c>Finished</c>; how it ended lives in the outcome.
    /// </summary>
    public Result ForceFinish(Guid adminId, GameOutcome? outcome = null)
    {
        if (Status != GameSessionStatus.InProgress)
        {
            return DomainErrors.GameSession.NotInProgress(Id);
        }

        ApplyOutcome(outcome ?? GameOutcome.Aborted(_participants.Select(p => p.PlayerId), "AdminForceFinish"));
        FinishInternal(adminId, SessionTransitionType.ForceFinished);
        return Result.Success();
    }

    /// <summary>
    /// Rolls the session back to a target step: restores status/turn/step from the
    /// journal, marks superseded entries, and appends a RolledBackTo annotation.
    /// </summary>
    public Result RollbackTo(int targetStepNumber)
    {
        if (targetStepNumber < 0 || targetStepNumber >= CurrentStepNumber)
        {
            return DomainErrors.GameSession.InvalidTargetStep(Id, targetStepNumber);
        }

        // Restore the turn participant recorded at the target step.
        var targetTurn = _turnHistory
            .Where(t => t.StepNumber == targetStepNumber)
            .OrderBy(t => t.OccurredAtUtc)
            .LastOrDefault();

        CurrentStepNumber = targetStepNumber;
        CurrentTurnParticipantId = targetTurn?.ActedByParticipantId ?? _participants.OrderBy(p => p.TurnOrder).First().PlayerId;

        // Mark all journal entries beyond the target step as superseded.
        foreach (var t in _turnHistory.Where(t => t.StepNumber > targetStepNumber))
        {
            t.MarkSuperseded();
        }

        foreach (var s in _stateHistory.Where(s => s.StepNumber > targetStepNumber))
        {
            s.MarkSuperseded();
        }

        // Re-open a finished session so play can continue from the target step.
        if (Status == GameSessionStatus.Finished)
        {
            Status = GameSessionStatus.InProgress;
            FinishedAtUtc = null;
        }

        _stateHistory.Add(SessionStateHistory.Record(
            Id, CurrentStepNumber, Status, Status, SessionTransitionType.RolledBackTo, null));

        return Result.Success();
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

    private void FinishInternal(Guid triggeredBy, SessionTransitionType transitionType)
    {
        var from = Status;
        Status = GameSessionStatus.Finished;
        FinishedAtUtc = DateTime.UtcNow;
        _stateHistory.Add(SessionStateHistory.Record(
            Id, CurrentStepNumber, from, Status, transitionType, triggeredBy));

        AddDomainEvent(new GameSessionFinishedDomainEvent(
            Id,
            EndKind ?? GameEndKind.Aborted,
            EndReason,
            _participants.Select(p => new ParticipantResult(p.PlayerId, p.Standing, p.Rank, p.Score)).ToList()));
    }

    public bool HasParticipant(Guid playerId) => _participants.Any(p => p.PlayerId == playerId);
}
