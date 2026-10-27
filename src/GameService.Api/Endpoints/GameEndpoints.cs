using System.Text.Json;
using MediatR;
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

        app.MapGet("/admin/sessions", GetAdminSessions).RequireAuthorization("platform.admin");
        app.MapGet("/admin/sessions/{id:guid}/history", GetSessionHistory).RequireAuthorization("platform.admin");
        app.MapPost("/admin/sessions/{id:guid}/force-finish", ForceFinish).RequireAuthorization("platform.admin");
        app.MapPost("/admin/sessions/{id:guid}/rollback", Rollback).RequireAuthorization("platform.admin");

        return app;
    }

    private static async Task<IResult> GetMySessions(IMediator mediator, IUserContext userContext, CancellationToken ct)
    {
        if (!Guid.TryParse(userContext.UserId, out var userId))
        {
            return Results.Unauthorized();
        }

        var result = await mediator.Send(new GetMySessionsQuery(userId), ct);
        return Results.Ok(result);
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

        var action = request.Action switch
        {
            "EndTurn" => TurnAction.EndTurn,
            "Finish" => TurnAction.Finish,
            "Move" => TurnAction.Move(request.Payload),
            _ => null
        };

        if (action is null)
        {
            // An unknown action value is a malformed request field (400), not a domain-rule violation.
            // ProblemDetails shape (errors + errorCode) keeps it consistent with the other error paths.
            return Results.ValidationProblem(
                new Dictionary<string, string[]> { ["action"] = ["Action must be 'EndTurn', 'Finish' or 'Move'."] },
                extensions: new Dictionary<string, object?> { ["errorCode"] = "General.Validation" });
        }

        var result = await mediator.Send(new MakeTurnCommand(id, userId, action), ct);
        return result.ToProblem(http);
    }

    private static async Task<IResult> GetAdminSessions(IMediator mediator, CancellationToken ct)
    {
        var result = await mediator.Send(new GetAdminSessionsQuery(), ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> GetSessionHistory(Guid id, IMediator mediator, CancellationToken ct)
    {
        var (turns, states) = await mediator.Send(new GetSessionHistoryQuery(id), ct);
        return Results.Ok(new { turns, states });
    }

    private static async Task<IResult> ForceFinish(Guid id, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        if (!Guid.TryParse(userContext.UserId, out var adminId))
        {
            return Results.Unauthorized();
        }

        var result = await mediator.Send(new ForceFinishCommand(id, adminId), ct);
        return result.ToProblem(http);
    }

    private static async Task<IResult> Rollback(Guid id, RollbackRequest request, IMediator mediator, HttpContext http, CancellationToken ct)
    {
        var result = await mediator.Send(new RollbackCommand(id, request.TargetStepNumber), ct);
        return result.ToProblem(http);
    }
}

/// <summary>A turn: <c>Action</c> is EndTurn / Finish / Move; <c>Payload</c> is the game's move contract as a JSON object.</summary>
public sealed record MakeTurnRequest(string Action, JsonElement? Payload = null);

/// <summary>A setup submission: <c>Setup</c> is the game's setup contract (e.g. the Battleship fleet) as a JSON object.</summary>
public sealed record SubmitSetupRequest(JsonElement? Setup);
public sealed record RollbackRequest(int TargetStepNumber);
