using System.Text.Json;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Application.Dto;

/// <summary>
/// A game session. Its board and options are structured JSON in the game's own contracts, never JSON-encoded strings;
/// built from the entity, the board is the server's whole state (an admin's, the cache's), and a player's read replaces
/// it with that player's own view.
/// </summary>
public sealed record GameSessionDto
{
    /// <summary>The session's id.</summary>
    public required Guid Id { get; init; }

    /// <summary>What the session was created from.</summary>
    public required GameSessionOriginType OriginType { get; init; }

    /// <summary>The id of what it was created from — an invite's.</summary>
    public required Guid OriginId { get; init; }

    /// <summary>The kind of game whose rules play it: <c>tictactoe</c>, <c>battleship</c>, <c>reversi</c> or <c>stub</c>.</summary>
    public required string GameType { get; init; }

    /// <summary>The session's phase.</summary>
    public required GameSessionStatus Status { get; init; }

    /// <summary>
    /// The player whose turn it is; null in the setup phase. Once the game has ended, whose turn it was when it ended.
    /// </summary>
    public required Guid? CurrentTurnParticipantId { get; init; }

    /// <summary>How many turns the game has had: 0 before the first — the step a rollback names.</summary>
    public required int CurrentStepNumber { get; init; }

    /// <summary>
    /// The board, in the game's own view contract: to a player, that player's view — what the game hides from them is not
    /// in it; to an admin, the server's whole state.
    /// </summary>
    public required JsonElement BoardState { get; init; }

    /// <summary>The game's options, as the game made them when the session was created (a board's size, who plays which side).</summary>
    public required JsonElement ConfigJson { get; init; }

    /// <summary>How the game ended; null until it has.</summary>
    public required GameEndKind? EndKind { get; init; }

    /// <summary>
    /// Why it ended, in the game's words or the platform's (<c>ThreeInARow</c>, <c>AdminForceFinish</c>); null until it has.
    /// </summary>
    public required string? EndReason { get; init; }

    /// <summary>When the session was created, in UTC.</summary>
    public required DateTime CreatedAtUtc { get; init; }

    /// <summary>When the game ended, in UTC; null until it has, and again once a rollback re-opens it.</summary>
    public required DateTime? FinishedAtUtc { get; init; }

    /// <summary>The seats in turn order — the first plays first.</summary>
    public required IReadOnlyList<GameSessionPlayerDto> Participants { get; init; }

    public static GameSessionDto FromEntity(GameSession entity) => new()
    {
        Id = entity.Id,
        OriginType = entity.OriginType,
        OriginId = entity.OriginId,
        GameType = entity.GameType,
        Status = entity.Status,
        CurrentTurnParticipantId = entity.CurrentTurnParticipantId,
        CurrentStepNumber = entity.CurrentStepNumber,
        BoardState = entity.BoardState,
        ConfigJson = entity.ConfigJson,
        EndKind = entity.EndKind,
        EndReason = entity.EndReason,
        CreatedAtUtc = entity.CreatedAtUtc,
        FinishedAtUtc = entity.FinishedAtUtc,
        Participants = entity.Participants.Select(GameSessionPlayerDto.FromEntity).ToList()
    };
}

/// <summary>A player's seat in a game session, with the player's result once the game has ended.</summary>
public sealed record GameSessionPlayerDto
{
    /// <summary>The seat's id.</summary>
    public required Guid Id { get; init; }

    /// <summary>The player's id.</summary>
    public required Guid PlayerId { get; init; }

    /// <summary>The seat's place in the turn order, from 0 — the first plays first.</summary>
    public required int TurnOrder { get; init; }

    /// <summary>The player's result; <c>Undecided</c> until the game has ended, and in a game ended without a result.</summary>
    public required ParticipantStanding Standing { get; init; }

    /// <summary>The player's place by the result, from 1, tied players sharing it; null without a result.</summary>
    public required int? Rank { get; init; }

    /// <summary>The player's points in a game that counts them (to 0.001); null in one that does not.</summary>
    public required decimal? Score { get; init; }

    public static GameSessionPlayerDto FromEntity(GameSessionPlayer entity) => new()
    {
        Id = entity.Id,
        PlayerId = entity.PlayerId,
        TurnOrder = entity.TurnOrder,
        Standing = entity.Standing,
        Rank = entity.Rank,
        Score = entity.Score
    };
}

/// <summary>A turn in a game session's history.</summary>
public sealed record TurnHistoryDto
{
    /// <summary>The turn's id.</summary>
    public required Guid Id { get; init; }

    /// <summary>The step the turn made, from 1; a step a rollback undid is made again by a later turn.</summary>
    public required int StepNumber { get; init; }

    /// <summary>The player who made it.</summary>
    public required Guid ActedByParticipantId { get; init; }

    /// <summary>What it did: <c>Move</c>, <c>EndTurn</c> or <c>Finish</c>.</summary>
    public required string ActionType { get; init; }

    /// <summary>The move as the game read it, in its move contract; null for <c>EndTurn</c> and <c>Finish</c>.</summary>
    public required JsonElement? ActionPayload { get; init; }

    /// <summary>The server's whole board right after the turn — what a rollback to its step restores.</summary>
    public required JsonElement BoardStateAfter { get; init; }

    /// <summary>Whose turn came next; null when this turn ended the game.</summary>
    public required Guid? NextTurnParticipantId { get; init; }

    /// <summary>Whether a rollback undid it.</summary>
    public required bool IsSuperseded { get; init; }

    /// <summary>When it was made, in UTC.</summary>
    public required DateTime OccurredAtUtc { get; init; }

    public static TurnHistoryDto FromEntity(TurnHistory entity) => new()
    {
        Id = entity.Id,
        StepNumber = entity.StepNumber,
        ActedByParticipantId = entity.ActedByParticipantId,
        ActionType = entity.ActionType,
        ActionPayload = entity.ActionPayload,
        BoardStateAfter = entity.BoardStateAfter,
        NextTurnParticipantId = entity.NextTurnParticipantId,
        IsSuperseded = entity.IsSuperseded,
        OccurredAtUtc = entity.OccurredAtUtc
    };
}

/// <summary>A game session's history.</summary>
/// <param name="Turns">A page of its turns, by step.</param>
/// <param name="States">Its status transitions, newest first, at most 100.</param>
public sealed record SessionHistoryDto(CursorPage<TurnHistoryDto> Turns, IReadOnlyList<SessionStateHistoryDto> States);

/// <summary>A change of a game session's status.</summary>
public sealed record SessionStateHistoryDto
{
    /// <summary>The transition's id.</summary>
    public required Guid Id { get; init; }

    /// <summary>The step the session stood at.</summary>
    public required int StepNumber { get; init; }

    /// <summary>The status the session left.</summary>
    public required GameSessionStatus FromStatus { get; init; }

    /// <summary>The status it entered.</summary>
    public required GameSessionStatus ToStatus { get; init; }

    /// <summary>What moved it.</summary>
    public required SessionTransitionType TransitionType { get; init; }

    /// <summary>Whether a rollback undid it.</summary>
    public required bool IsSuperseded { get; init; }

    /// <summary>When it happened, in UTC.</summary>
    public required DateTime OccurredAtUtc { get; init; }

    /// <summary>
    /// Who ended the game — the player whose turn ended it, or the admin who did; null for a start and a rollback.
    /// </summary>
    public required Guid? TriggeredBy { get; init; }

    public static SessionStateHistoryDto FromEntity(SessionStateHistory entity) => new()
    {
        Id = entity.Id,
        StepNumber = entity.StepNumber,
        FromStatus = entity.FromStatus,
        ToStatus = entity.ToStatus,
        TransitionType = entity.TransitionType,
        IsSuperseded = entity.IsSuperseded,
        OccurredAtUtc = entity.OccurredAtUtc,
        TriggeredBy = entity.TriggeredBy
    };
}
