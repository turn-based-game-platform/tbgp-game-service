using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Platform.Shared.Kernel.Paging;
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
    // What a command on a session may be refused with beside the platform's own answers: a session that is not there (or
    // not the caller's), a state that cannot take the command or a concurrent change of the session, and what the
    // domain's or the game's rules refuse.
    private static readonly int[] CommandRefusals =
        [StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status422UnprocessableEntity];

    public static IEndpointRouteBuilder MapGameEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/sessions").WithTags("Game");

        group.MapGet("/mine", GetMySessions).RequireAuthorization();
        group.MapGet("/{id:guid}", GetSession).RequireAuthorization().ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/{id:guid}/setup", SubmitSetup).RequireAuthorization().ProducesProblems(CommandRefusals);
        group.MapPost("/{id:guid}/turns", MakeTurn).RequireAuthorization().ProducesProblems(CommandRefusals);

        app.MapGet("/admin/sessions", GetAdminSessions).RequireAuthorization(PlatformPolicies.Admin);
        app.MapGet("/admin/sessions/{id:guid}/history", GetSessionHistory).RequireAuthorization(PlatformPolicies.Admin)
            .ProducesProblem(StatusCodes.Status404NotFound);
        app.MapPost("/admin/sessions/{id:guid}/force-finish", ForceFinish).RequireAuthorization(PlatformPolicies.Admin)
            .ProducesProblems(CommandRefusals);
        app.MapPost("/admin/sessions/{id:guid}/rollback", Rollback).RequireAuthorization(PlatformPolicies.Admin)
            .ProducesProblems(CommandRefusals);

        return app;
    }

    private static RouteHandlerBuilder ProducesProblems(this RouteHandlerBuilder route, int[] statuses)
    {
        foreach (var status in statuses)
        {
            route.ProducesProblem(status);
        }

        return route;
    }

    // A player's games: a cursor feed, newest first, each game in the caller's own view.
    private static async Task<Ok<CursorPage<GameSessionDto>>> GetMySessions(
        IMediator mediator, IUserContext userContext, CancellationToken ct,
        [FromQuery] int limit = ListLimits.DefaultLimit, [FromQuery] string? before = null, [FromQuery] string? after = null,
        [FromQuery] string? sort = null, [FromQuery] EnumName<GameSessionStatus>? status = null, [FromQuery] string? gameType = null)
    {
        var page = new CursorPageRequest(limit, before, after, sort);
        return TypedResults.Ok(await mediator.Send(new GetMySessionsQuery(userContext.RequireUserId(), page, status?.Value, gameType), ct));
    }

    private static async Task<Results<Ok<GameSessionDto>, ProblemHttpResult>> GetSession(
        Guid id, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        var result = await mediator.Send(new GetSessionQuery(id, userContext.RequireUserId()), ct);
        return result.ToResponse(http);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SubmitSetup(
        Guid id, SubmitSetupRequest request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        // A missing setup reaches the processor as Undefined, which rejects it with its own typed error (422).
        var result = await mediator.Send(new SubmitSetupCommand(id, userContext.RequireUserId(), request.Setup ?? default), ct);
        return result.ToResponse(http);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> MakeTurn(
        Guid id, MakeTurnRequest request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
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
        return result.ToResponse(http);
    }

    // The admin registry: every session, newest first unless another order is named.
    private static async Task<Ok<PageResult<GameSessionDto>>> GetAdminSessions(
        IMediator mediator, CancellationToken ct,
        [FromQuery] EnumName<GameSessionStatus>? status = null, [FromQuery] string? gameType = null, [FromQuery] string? sort = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = ListLimits.DefaultPageSize)
    {
        var result = await mediator.Send(new GetAdminSessionsQuery(new OffsetPageRequest(page, pageSize, sort), status?.Value, gameType), ct);
        return TypedResults.Ok(PageResult<GameSessionDto>.Create(result.Items, result.TotalItems, page, pageSize));
    }

    // A session's history: its turns as a cursor feed by step, and its status transitions (few, and bounded).
    private static async Task<Results<Ok<SessionHistoryDto>, ProblemHttpResult>> GetSessionHistory(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct,
        [FromQuery] int limit = ListLimits.DefaultLimit, [FromQuery] string? before = null, [FromQuery] string? after = null,
        [FromQuery] string? sort = null)
    {
        var result = await mediator.Send(new GetSessionHistoryQuery(id, new CursorPageRequest(limit, before, after, sort)), ct);
        return result.ToResponse(http);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> ForceFinish(
        Guid id, ForceFinishRequest? request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        // No body ends the game without a result (aborted); a body carries the admin's verdict.
        var cmd = new ForceFinishCommand(id, userContext.RequireUserId(), request?.EndKind ?? GameEndKind.Aborted, request?.WinnerId);
        var result = await mediator.Send(cmd, ct);
        return result.ToResponse(http);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> Rollback(
        Guid id, RollbackRequest request, IMediator mediator, HttpContext http, CancellationToken ct)
    {
        var result = await mediator.Send(new RollbackCommand(id, request.TargetStepNumber), ct);
        return result.ToResponse(http);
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

/// <summary>
/// A rollback: the step whose position the game returns to — <see cref="GameSession.StartStepNumber"/> is the position
/// play began from. The bound is the document's, for a client; the validator holds it.
/// </summary>
public sealed record RollbackRequest([property: Range(GameSession.StartStepNumber, int.MaxValue)] int TargetStepNumber);

/// <summary>
/// An admin's verdict on a game they end: <c>EndKind</c> Aborted (no result — also what an empty body means),
/// Draw, or Decided with the <c>WinnerId</c> awarded the win.
/// </summary>
public sealed record ForceFinishRequest(GameEndKind? EndKind = null, Guid? WinnerId = null);
