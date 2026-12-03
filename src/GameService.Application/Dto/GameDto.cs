using System.Text.Json;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Application.Dto;

/// <summary>
/// A game session on the wire. <see cref="BoardState"/> and <see cref="ConfigJson"/> are structured JSON
/// (nested objects in the game's own contracts, never JSON-encoded strings). As built from the entity the
/// board is the RAW server state (admin view, cache); player-facing reads replace it with that player's
/// own view via <see cref="PlayerViewProjection.ForPlayer"/>.
/// </summary>
public sealed record GameSessionDto
{
    public required Guid Id { get; init; }
    public required GameSessionOriginType OriginType { get; init; }
    public required Guid OriginId { get; init; }
    public required string GameType { get; init; }
    public required GameSessionStatus Status { get; init; }
    public required Guid? CurrentTurnParticipantId { get; init; }
    public required int CurrentStepNumber { get; init; }
    public required JsonElement BoardState { get; init; }
    public required JsonElement ConfigJson { get; init; }
    public required GameEndKind? EndKind { get; init; }
    public required string? EndReason { get; init; }
    public required DateTime CreatedAtUtc { get; init; }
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

public sealed record GameSessionPlayerDto
{
    public required Guid Id { get; init; }
    public required Guid PlayerId { get; init; }
    public required int TurnOrder { get; init; }
    public required ParticipantStanding Standing { get; init; }
    public required int? Rank { get; init; }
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

public sealed record TurnHistoryDto
{
    public required Guid Id { get; init; }
    public required int StepNumber { get; init; }
    public required Guid ActedByParticipantId { get; init; }
    public required string ActionType { get; init; }
    /// <summary>The move payload as structured JSON (the game's move contract); null for EndTurn / Finish.</summary>
    public required JsonElement? ActionPayload { get; init; }

    /// <summary>The raw board right after this turn (admin view — what a rollback to this step restores).</summary>
    public required JsonElement BoardStateAfter { get; init; }

    /// <summary>Whose turn came next; null when this turn finished the game.</summary>
    public required Guid? NextTurnParticipantId { get; init; }
    public required bool IsSuperseded { get; init; }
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

/// <summary>A session's history: a page of its turns, and its status transitions (few, and bounded).</summary>
public sealed record SessionHistoryDto(CursorPage<TurnHistoryDto> Turns, IReadOnlyList<SessionStateHistoryDto> States);

public sealed record SessionStateHistoryDto
{
    public required Guid Id { get; init; }
    public required int StepNumber { get; init; }
    public required GameSessionStatus FromStatus { get; init; }
    public required GameSessionStatus ToStatus { get; init; }
    public required SessionTransitionType TransitionType { get; init; }
    public required bool IsSuperseded { get; init; }
    public required DateTime OccurredAtUtc { get; init; }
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
