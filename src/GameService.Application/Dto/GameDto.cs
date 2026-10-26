using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Application.Dto;

public sealed record GameSessionDto
{
    public Guid Id { get; init; }
    public string OriginType { get; init; } = null!;
    public Guid OriginId { get; init; }
    public string GameType { get; init; } = null!;
    public string Status { get; init; } = null!;
    public Guid? CurrentTurnParticipantId { get; init; }
    public int CurrentStepNumber { get; init; }
    public string BoardState { get; init; } = null!;
    public string ConfigJson { get; init; } = null!;
    public string? EndKind { get; init; }
    public string? EndReason { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime? FinishedAtUtc { get; init; }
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
    public string? ActionPayload { get; init; }
    public bool IsSuperseded { get; init; }
    public DateTime OccurredAtUtc { get; init; }

    public static TurnHistoryDto FromEntity(TurnHistory entity) => new()
    {
        Id = entity.Id,
        StepNumber = entity.StepNumber,
        ActedByParticipantId = entity.ActedByParticipantId,
        ActionType = entity.ActionType,
        ActionPayload = entity.ActionPayload,
        IsSuperseded = entity.IsSuperseded,
        OccurredAtUtc = entity.OccurredAtUtc
    };
}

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
