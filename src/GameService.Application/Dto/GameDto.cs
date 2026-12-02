using System.Text.Json;
using Platform.Shared.Kernel.Paging;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Application.Dto;

/// <summary>
/// A game session on the wire. <see cref="BoardState"/> and <see cref="ConfigJson"/> are structured JSON
/// (nested objects in the game's own contracts, never JSON-encoded strings). As built from the entity the
/// board is the RAW server state (admin view, cache); player-facing reads replace it with that player's
/// own view via <see cref="PlayerViewProjection.ForPlayer"/>.
/// </summary>
public sealed record GameSessionDto
{
    public Guid Id { get; init; }
    public string OriginType { get; init; } = null!;
    public Guid OriginId { get; init; }
    public string GameType { get; init; } = null!;
    public string Status { get; init; } = null!;
    public Guid? CurrentTurnParticipantId { get; init; }
    public int CurrentStepNumber { get; init; }
    public JsonElement BoardState { get; init; }
    public JsonElement ConfigJson { get; init; }
    public string? EndKind { get; init; }
    public string? EndReason { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime? FinishedAtUtc { get; init; }

    /// <summary>The seats in turn order — the first plays first.</summary>
    public IReadOnlyList<GameSessionPlayerDto> Participants { get; init; } = [];

    public static GameSessionDto FromEntity(GameSession entity) => new()
    {
        Id = entity.Id,
        OriginType = entity.OriginType.ToString(),
        OriginId = entity.OriginId,
        GameType = entity.GameType,
        Status = entity.Status.ToString(),
        CurrentTurnParticipantId = entity.CurrentTurnParticipantId,
        CurrentStepNumber = entity.CurrentStepNumber,
        BoardState = entity.BoardState,
        ConfigJson = entity.ConfigJson,
        EndKind = entity.EndKind?.ToString(),
        EndReason = entity.EndReason,
        CreatedAtUtc = entity.CreatedAtUtc,
        FinishedAtUtc = entity.FinishedAtUtc,
        Participants = entity.Participants.Select(GameSessionPlayerDto.FromEntity).ToList()
    };
}

public sealed record GameSessionPlayerDto
{
    public Guid Id { get; init; }
    public Guid PlayerId { get; init; }
    public int TurnOrder { get; init; }
    public string Standing { get; init; } = null!;
    public int? Rank { get; init; }
    public decimal? Score { get; init; }

    public static GameSessionPlayerDto FromEntity(GameSessionPlayer entity) => new()
    {
        Id = entity.Id,
        PlayerId = entity.PlayerId,
        TurnOrder = entity.TurnOrder,
        Standing = entity.Standing.ToString(),
        Rank = entity.Rank,
        Score = entity.Score
    };
}

public sealed record TurnHistoryDto
{
    public Guid Id { get; init; }
    public int StepNumber { get; init; }
    public Guid ActedByParticipantId { get; init; }
    public string ActionType { get; init; } = null!;
    /// <summary>The move payload as structured JSON (the game's move contract); null for EndTurn / Finish.</summary>
    public JsonElement? ActionPayload { get; init; }

    /// <summary>The raw board right after this turn (admin view — what a rollback to this step restores).</summary>
    public JsonElement BoardStateAfter { get; init; }

    /// <summary>Whose turn came next; null when this turn finished the game.</summary>
    public Guid? NextTurnParticipantId { get; init; }
    public bool IsSuperseded { get; init; }
    public DateTime OccurredAtUtc { get; init; }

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
    public Guid Id { get; init; }
    public int StepNumber { get; init; }
    public string FromStatus { get; init; } = null!;
    public string ToStatus { get; init; } = null!;
    public string TransitionType { get; init; } = null!;
    public bool IsSuperseded { get; init; }
    public DateTime OccurredAtUtc { get; init; }
    public Guid? TriggeredBy { get; init; }

    public static SessionStateHistoryDto FromEntity(SessionStateHistory entity) => new()
    {
        Id = entity.Id,
        StepNumber = entity.StepNumber,
        FromStatus = entity.FromStatus.ToString(),
        ToStatus = entity.ToStatus.ToString(),
        TransitionType = entity.TransitionType.ToString(),
        IsSuperseded = entity.IsSuperseded,
        OccurredAtUtc = entity.OccurredAtUtc,
        TriggeredBy = entity.TriggeredBy
    };
}
