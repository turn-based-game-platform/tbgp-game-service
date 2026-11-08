using System.Text.Json;
using FluentValidation;
using FluentValidation.Results;
using FluentValidation.Validators;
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
        [FromQuery] string? sort = null, [FromQuery] GameSessionStatus? status = null, [FromQuery] string? gameType = null)
    {
        if (!Guid.TryParse(userContext.UserId, out var userId))
        {
            return Results.Unauthorized();
        }

        var page = new CursorPageRequest(limit, before, after, sort);
        return Results.Ok(await mediator.Send(new GetMySessionsQuery(userId, page, status, gameType), ct));
    }

    private static async Task<IResult> GetSession(Guid id, IMediator mediator, IUserContext userContext, CancellationToken ct)
    {
        if (!Guid.TryParse(userContext.UserId, out var userId))
        {
            return Results.Unauthorized();
        }

        var result = await mediator.Send(new GetSessionQuery(id, userId), ct);
        return result is null ? Results.NotFound() : Results.Ok(result);
    }

    private static async Task<IResult> SubmitSetup(Guid id, SubmitSetupRequest request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        if (!Guid.TryParse(userContext.UserId, out var userId))
        {
            return Results.Unauthorized();
        }

        // A missing setup reaches the processor as Undefined, which rejects it with its own typed error (422).
        var result = await mediator.Send(new SubmitSetupCommand(id, userId, request.Setup ?? default), ct);
        return result.ToProblem(http);
    }

    private static async Task<IResult> MakeTurn(Guid id, MakeTurnRequest request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        if (!Guid.TryParse(userContext.UserId, out var userId))
        {
            return Results.Unauthorized();
        }

        // An unknown action name never gets here: the typed field fails binding (400 naming "action"). A bare
        // number the enum does not define still binds, so it is refused the same way the validators refuse one.
        var action = request.Action switch
        {
            TurnActionKind.EndTurn => TurnAction.EndTurn,
            TurnActionKind.Finish => TurnAction.Finish,
            TurnActionKind.Move => TurnAction.Move(request.Payload),
            _ => throw new ValidationException(
            [
                new ValidationFailure("action", "Action must be EndTurn, Finish or Move.")
                {
                    ErrorCode = nameof(EnumValidator<object, object>)
                }
            ])
        };

        var result = await mediator.Send(new MakeTurnCommand(id, userId, action), ct);
        return result.ToProblem(http);
    }

    // The admin registry: every session, newest first unless another order is named.
    private static async Task<IResult> GetAdminSessions(
        IMediator mediator, CancellationToken ct,
        [FromQuery] GameSessionStatus? status = null, [FromQuery] string? gameType = null, [FromQuery] string? sort = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = ListLimits.DefaultPageSize)
    {
        var result = await mediator.Send(new GetAdminSessionsQuery(new OffsetPageRequest(page, pageSize, sort), status, gameType), ct);
        return Results.Ok(PageResult<GameSessionDto>.Create(result.Items, result.TotalItems, page, pageSize));
    }

    // A session's history: its turns as a cursor feed by step, and its status transitions (few, and bounded).
    private static async Task<IResult> GetSessionHistory(
        Guid id, IMediator mediator, CancellationToken ct,
        [FromQuery] int limit = ListLimits.DefaultLimit, [FromQuery] string? before = null, [FromQuery] string? after = null,
        [FromQuery] string? sort = null)
    {
        var (turns, states) = await mediator.Send(new GetSessionHistoryQuery(id, new CursorPageRequest(limit, before, after, sort)), ct);
        return Results.Ok(new { turns, states });
    }

    private static async Task<IResult> ForceFinish(
        Guid id, ForceFinishRequest? request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        if (!Guid.TryParse(userContext.UserId, out var adminId))
        {
            return Results.Unauthorized();
        }

        // No body ends the game without a result (aborted); a body carries the admin's verdict.
        var cmd = new ForceFinishCommand(id, adminId, request?.EndKind ?? GameEndKind.Aborted, request?.WinnerId);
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
