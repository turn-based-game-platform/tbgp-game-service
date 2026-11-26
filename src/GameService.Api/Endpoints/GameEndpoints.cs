using System.Diagnostics;
using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Platform.Shared.Kernel.Paging;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Security;
using Platform.Shared.Web;
using TurnBasedGame.GameService.Application.Commands.ForceFinish;
using TurnBasedGame.GameService.Application.Commands.MakeTurn;
using TurnBasedGame.GameService.Application.Commands.Rollback;
using TurnBasedGame.GameService.Application.Commands.SubmitSetup;
using TurnBasedGame.GameService.Application.Dto;
using TurnBasedGame.GameService.Application.Queries.GetAdminSessions;
using TurnBasedGame.GameService.Application.Queries.GetMySessions;
using TurnBasedGame.GameService.Application.Queries.GetSession;
using TurnBasedGame.GameService.Application.Queries.GetSessionHistory;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Api.Endpoints;

public static class GameEndpoints
{
    public static IEndpointRouteBuilder MapGameEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/sessions").WithTags("Game");

        group.MapGet("/mine", GetMySessions).RequireAuthorization();
        group.MapGet("/{id:guid}", GetSession).RequireAuthorization();
        group.MapPost("/{id:guid}/setup", SubmitSetup).RequireAuthorization();
        group.MapPost("/{id:guid}/turns", MakeTurn).RequireAuthorization();

        app.MapGet("/admin/sessions", GetAdminSessions).RequireAuthorization(PlatformPolicies.Admin);
        app.MapGet("/admin/sessions/{id:guid}/history", GetSessionHistory).RequireAuthorization(PlatformPolicies.Admin);
        app.MapPost("/admin/sessions/{id:guid}/force-finish", ForceFinish).RequireAuthorization(PlatformPolicies.Admin);
        app.MapPost("/admin/sessions/{id:guid}/rollback", Rollback).RequireAuthorization(PlatformPolicies.Admin);

        return app;
    }

    // A player's games: a cursor feed, newest first, each game in the caller's own view.
    private static async Task<IResult> GetMySessions(
        IMediator mediator, IUserContext userContext, CancellationToken ct,
        [FromQuery] int limit = ListLimits.DefaultLimit, [FromQuery] string? before = null, [FromQuery] string? after = null,
        [FromQuery] string? sort = null, [FromQuery] EnumName<GameSessionStatus>? status = null, [FromQuery] string? gameType = null)
    {
        var page = new CursorPageRequest(limit, before, after, sort);
        return Results.Ok(await mediator.Send(new GetMySessionsQuery(userContext.RequireUserId(), page, status?.Value, gameType), ct));
    }

    private static async Task<IResult> GetSession(Guid id, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        var result = await mediator.Send(new GetSessionQuery(id, userContext.RequireUserId()), ct);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToProblem(http);
    }

    private static async Task<IResult> SubmitSetup(Guid id, SubmitSetupRequest request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        // A missing setup reaches the processor as Undefined, which rejects it with its own typed error (422).
        var result = await mediator.Send(new SubmitSetupCommand(id, userContext.RequireUserId(), request.Setup ?? default), ct);
        return result.ToProblem(http);
    }

    private static async Task<IResult> MakeTurn(Guid id, MakeTurnRequest request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        var userId = userContext.RequireUserId();

        // Anything but a named action fails binding (a 400 naming "action"); only the compiler still asks for the last arm.
        var action = request.Action switch
        {
            TurnActionKind.EndTurn => TurnAction.EndTurn,
            TurnActionKind.Finish => TurnAction.Finish,
            TurnActionKind.Move => TurnAction.Move(request.Payload),
            _ => throw new UnreachableException()
        };

        var result = await mediator.Send(new MakeTurnCommand(id, userId, action), ct);
        return result.ToProblem(http);
    }

    // The admin registry: every session, newest first unless another order is named.
    private static async Task<IResult> GetAdminSessions(
        IMediator mediator, CancellationToken ct,
        [FromQuery] EnumName<GameSessionStatus>? status = null, [FromQuery] string? gameType = null, [FromQuery] string? sort = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = ListLimits.DefaultPageSize)
    {
        var result = await mediator.Send(new GetAdminSessionsQuery(new OffsetPageRequest(page, pageSize, sort), status?.Value, gameType), ct);
        return Results.Ok(PageResult<GameSessionDto>.Create(result.Items, result.TotalItems, page, pageSize));
    }

    // A session's history: its turns as a cursor feed by step, and its status transitions (few, and bounded).
    private static async Task<IResult> GetSessionHistory(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct,
        [FromQuery] int limit = ListLimits.DefaultLimit, [FromQuery] string? before = null, [FromQuery] string? after = null,
        [FromQuery] string? sort = null)
    {
        var result = await mediator.Send(new GetSessionHistoryQuery(id, new CursorPageRequest(limit, before, after, sort)), ct);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToProblem(http);
    }

    private static async Task<IResult> ForceFinish(
        Guid id, ForceFinishRequest? request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        // No body ends the game without a result (aborted); a body carries the admin's verdict.
        var cmd = new ForceFinishCommand(id, userContext.RequireUserId(), request?.EndKind ?? GameEndKind.Aborted, request?.WinnerId);
        var result = await mediator.Send(cmd, ct);
        return result.ToProblem(http);
    }

    private static async Task<IResult> Rollback(Guid id, RollbackRequest request, IMediator mediator, HttpContext http, CancellationToken ct)
    {
        var result = await mediator.Send(new RollbackCommand(id, request.TargetStepNumber), ct);
        return result.ToProblem(http);
    }
}

/// <summary>A turn: <c>Action</c> is EndTurn / Finish / Move; <c>Payload</c> is the game's move contract as a JSON object.</summary>
public sealed record MakeTurnRequest(TurnActionKind Action, JsonElement? Payload = null);

/// <summary>What a turn does — typed, so the contract (and the OpenAPI schema the frontend is generated from) names the values.</summary>
public enum TurnActionKind
{
    EndTurn,
    Finish,
    Move
}

/// <summary>A setup submission: <c>Setup</c> is the game's setup contract (e.g. the Battleship fleet) as a JSON object.</summary>
public sealed record SubmitSetupRequest(JsonElement? Setup);
public sealed record RollbackRequest(int TargetStepNumber);

/// <summary>
/// An admin's verdict on a game they end: <c>EndKind</c> Aborted (no result — also what an empty body means),
/// Draw, or Decided with the <c>WinnerId</c> awarded the win.
/// </summary>
public sealed record ForceFinishRequest(GameEndKind? EndKind = null, Guid? WinnerId = null);
