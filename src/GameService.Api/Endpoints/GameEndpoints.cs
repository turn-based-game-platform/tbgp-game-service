using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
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
using SessionErrors = TurnBasedGame.GameService.Domain.Errors.DomainErrors.GameSession;

namespace TurnBasedGame.GameService.Api.Endpoints;

public static class GameEndpoints
{
    /// <summary>The tag of a game's sessions in the API document.</summary>
    public const string Tag = "Sessions";

    // What the games' rules refuse in a move and in a setup, each game's own codes: a game added names its codes here.
    // A refusal only a state the server itself wrote could give (a stored config it cannot read) is not a client's to
    // meet, and a game without a setup is refused by the session's status before its rules are asked.
    private static readonly string[] MoveRefusals =
    [
        StubErrors.InvalidAction,
        TicTacToeErrors.InvalidAction, TicTacToeErrors.InvalidMove, TicTacToeErrors.OutOfBounds, TicTacToeErrors.CellOccupied,
        BattleshipErrors.InvalidAction, BattleshipErrors.InvalidMove, BattleshipErrors.OutOfBounds, BattleshipErrors.AlreadyShot,
        ReversiErrors.InvalidAction, ReversiErrors.InvalidMove, ReversiErrors.OutOfBounds, ReversiErrors.IllegalMove
    ];

    private static readonly string[] SetupRefusals =
    [
        BattleshipErrors.InvalidSetup, BattleshipErrors.InvalidShip, BattleshipErrors.OutOfBounds, BattleshipErrors.Overlap,
        BattleshipErrors.Touching, BattleshipErrors.WrongFleet
    ];

    public static IEndpointRouteBuilder MapGameEndpoints(this IEndpointRouteBuilder app)
    {
        var sessions = app.MapGroup("/sessions").WithTags(Tag).RequireAuthorization();

        sessions.MapGet("/mine", GetMySessions).WithName(nameof(GetMySessions));
        sessions.MapGet("/{id:guid}", GetSession).WithName(nameof(GetSession))
            .ProducesError(StatusCodes.Status404NotFound, SessionErrors.NotFoundCode);
        sessions.MapPost("/{id:guid}/setup", SubmitSetup).WithName(nameof(SubmitSetup))
            .ProducesError(StatusCodes.Status404NotFound, SessionErrors.NotFoundCode)
            .ProducesError(StatusCodes.Status409Conflict, SessionErrors.NotInSetupCode, PlatformErrorCodes.ConcurrencyConflict)
            .ProducesError(StatusCodes.Status422UnprocessableEntity, SetupRefusals);
        sessions.MapPost("/{id:guid}/turns", MakeTurn).WithName(nameof(MakeTurn))
            .ProducesError(StatusCodes.Status404NotFound, SessionErrors.NotFoundCode)
            .ProducesError(StatusCodes.Status409Conflict,
                SessionErrors.NotInProgressCode, SessionErrors.NotYourTurnCode, PlatformErrorCodes.ConcurrencyConflict)
            .ProducesError(StatusCodes.Status422UnprocessableEntity, MoveRefusals);

        var admin = app.MapGroup("/admin/sessions").WithTags(Tag).RequireAuthorization(PlatformPolicies.Admin);

        admin.MapGet(string.Empty, GetAdminSessions).WithName(nameof(GetAdminSessions));
        admin.MapGet("/{id:guid}/history", GetSessionHistory).WithName(nameof(GetSessionHistory))
            .ProducesError(StatusCodes.Status404NotFound, SessionErrors.NotFoundCode);
        admin.MapPost("/{id:guid}/force-finish", ForceFinish).WithName(nameof(ForceFinish))
            .ProducesError(StatusCodes.Status404NotFound, SessionErrors.NotFoundCode)
            .ProducesError(StatusCodes.Status409Conflict, SessionErrors.NotInProgressCode, PlatformErrorCodes.ConcurrencyConflict)
            .ProducesError(StatusCodes.Status422UnprocessableEntity, SessionErrors.InvalidOutcomeCode);
        admin.MapPost("/{id:guid}/rollback", Rollback).WithName(nameof(Rollback))
            .ProducesError(StatusCodes.Status404NotFound, SessionErrors.NotFoundCode)
            .ProducesError(StatusCodes.Status409Conflict, PlatformErrorCodes.ConcurrencyConflict)
            .ProducesError(StatusCodes.Status422UnprocessableEntity, SessionErrors.InvalidTargetStepCode);

        return app;
    }

    /// <summary>List the caller's games</summary>
    /// <remarks>
    /// The games the caller has a seat in, newest first: a feed read by its cursor, each game in the caller's own view —
    /// what the game hides from a player is not in it.
    /// </remarks>
    /// <param name="sort">The order: <c>-id</c>, the default — the newest game first — or <c>id</c>.</param>
    /// <param name="status">Only the games in this status; every status without it.</param>
    /// <param name="gameType">Only the games of this kind (<c>tictactoe</c>, <c>battleship</c>, <c>reversi</c>,
    /// <c>stub</c>); every kind without it.</param>
    internal static async Task<Ok<CursorPage<GameSessionDto>>> GetMySessions(
        IMediator mediator, IUserContext userContext, CancellationToken ct,
        [FromQuery] int limit = ListLimits.DefaultLimit, [FromQuery] string? before = null, [FromQuery] string? after = null,
        [FromQuery] string? sort = null, [FromQuery] EnumName<GameSessionStatus>? status = null, [FromQuery] string? gameType = null)
    {
        var page = new CursorPageRequest(limit, before, after, sort);
        return TypedResults.Ok(await mediator.Send(new GetMySessionsQuery(userContext.RequireUserId(), page, status?.Value, gameType), ct));
    }

    /// <summary>Read one of the caller's games</summary>
    /// <remarks>
    /// The game in the caller's own view. A game the caller has no seat in is answered as one that does not exist.
    /// </remarks>
    /// <param name="id">The game's id.</param>
    internal static async Task<Results<Ok<GameSessionDto>, ProblemHttpResult>> GetSession(
        Guid id, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        var result = await mediator.Send(new GetSessionQuery(id, userContext.RequireUserId()), ct);
        return result.ToResponse(http);
    }

    /// <summary>Submit the caller's setup of a game</summary>
    /// <remarks>
    /// Only while the game is in its setup phase, which only a game that has one starts in; the game begins once every
    /// player's setup is in. The game's rules refuse a setup they do not take.
    /// </remarks>
    /// <param name="id">The game's id.</param>
    /// <param name="request">The caller's setup.</param>
    internal static async Task<Results<NoContent, ProblemHttpResult>> SubmitSetup(
        Guid id, SubmitSetupRequest request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        // A missing setup reaches the processor as Undefined, which rejects it with its own typed error (422).
        var result = await mediator.Send(new SubmitSetupCommand(id, userContext.RequireUserId(), request.Setup ?? default), ct);
        return result.ToResponse(http);
    }

    /// <summary>Make a turn in a game</summary>
    /// <remarks>
    /// Only the player whose turn it is, while the game is in progress. The game's rules decide the move and whose turn
    /// comes next, or end the game; every player is pushed their own view of the result.
    /// </remarks>
    /// <param name="id">The game's id.</param>
    /// <param name="request">The turn.</param>
    internal static async Task<Results<NoContent, ProblemHttpResult>> MakeTurn(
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

    /// <summary>List every game session</summary>
    /// <remarks>An admin's registry of every session, read by page, each with its raw state.</remarks>
    /// <param name="status">Only the sessions in this status; every status without it.</param>
    /// <param name="gameType">Only the sessions of this kind of game; every kind without it.</param>
    /// <param name="sort">The order: <c>-id</c>, the default — the newest first — or <c>id</c>; <c>finishedAt</c> or
    /// <c>-finishedAt</c> by when a game ended, a game not ended after every ended one.</param>
    internal static async Task<Ok<PageResult<GameSessionDto>>> GetAdminSessions(
        IMediator mediator, CancellationToken ct,
        [FromQuery] EnumName<GameSessionStatus>? status = null, [FromQuery] string? gameType = null, [FromQuery] string? sort = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = ListLimits.DefaultPageSize)
    {
        var result = await mediator.Send(new GetAdminSessionsQuery(new OffsetPageRequest(page, pageSize, sort), status?.Value, gameType), ct);
        return TypedResults.Ok(PageResult<GameSessionDto>.Create(result.Items, result.TotalItems, page, pageSize));
    }

    /// <summary>Read a game session's history</summary>
    /// <remarks>
    /// Its turns — a feed by step read by its cursor, a turn a rollback undid kept and marked — and its status
    /// transitions, newest first, at most 100.
    /// </remarks>
    /// <param name="id">The session's id.</param>
    /// <param name="sort">The order of the turns: <c>stepNumber</c>, the default, or <c>-stepNumber</c>.</param>
    internal static async Task<Results<Ok<SessionHistoryDto>, ProblemHttpResult>> GetSessionHistory(
        Guid id, IMediator mediator, HttpContext http, CancellationToken ct,
        [FromQuery] int limit = ListLimits.DefaultLimit, [FromQuery] string? before = null, [FromQuery] string? after = null,
        [FromQuery] string? sort = null)
    {
        var result = await mediator.Send(new GetSessionHistoryQuery(id, new CursorPageRequest(limit, before, after, sort)), ct);
        return result.ToResponse(http);
    }

    /// <summary>End a game with an admin's verdict</summary>
    /// <remarks>
    /// A game in progress ends at once: without a body, or with <c>Aborted</c>, it has no result; <c>Draw</c> and
    /// <c>Decided</c> are the admin's verdict.
    /// </remarks>
    /// <param name="id">The session's id.</param>
    /// <param name="request">The verdict; none ends the game without a result.</param>
    internal static async Task<Results<NoContent, ProblemHttpResult>> ForceFinish(
        Guid id, ForceFinishRequest? request, IMediator mediator, IUserContext userContext, HttpContext http, CancellationToken ct)
    {
        var cmd = new ForceFinishCommand(id, userContext.RequireUserId(), request?.EndKind ?? GameEndKind.Aborted, request?.WinnerId);
        var result = await mediator.Send(cmd, ct);
        return result.ToResponse(http);
    }

    /// <summary>Roll a game back to an earlier step</summary>
    /// <remarks>
    /// The board and whose turn it is return to how they stood right after that step; the later turns stay in the
    /// history, marked undone, and a game that had ended is in progress again. Every player is pushed their own view.
    /// </remarks>
    /// <param name="id">The session's id.</param>
    /// <param name="request">The step to return to.</param>
    internal static async Task<Results<NoContent, ProblemHttpResult>> Rollback(
        Guid id, RollbackRequest request, IMediator mediator, HttpContext http, CancellationToken ct)
    {
        var result = await mediator.Send(new RollbackCommand(id, request.TargetStepNumber), ct);
        return result.ToResponse(http);
    }
}

/// <summary>A turn of a game.</summary>
/// <param name="Action">What the turn does.</param>
/// <param name="Payload">The move, in the game's own move contract, with <c>Move</c>; none with the other actions.</param>
public sealed record MakeTurnRequest(TurnActionKind Action, JsonElement? Payload = null);

/// <summary>
/// What a turn does: <c>Move</c> — a move of the game, in its contract; <c>EndTurn</c> — the turn passes on, where the game
/// takes it; <c>Finish</c> — the player ends the game, where the game takes it.
/// </summary>
public enum TurnActionKind
{
    EndTurn,
    Finish,
    Move
}

/// <summary>A player's setup of a game.</summary>
/// <param name="Setup">The setup, in the game's own setup contract (a Battleship fleet).</param>
public sealed record SubmitSetupRequest(JsonElement? Setup);

/// <summary>A rollback of a game.</summary>
/// <param name="TargetStepNumber">The step whose position the game returns to: <c>0</c> is where play began, and the step is
/// before the game's current one.</param>
public sealed record RollbackRequest([property: Range(GameSession.StartStepNumber, int.MaxValue)] int TargetStepNumber);

/// <summary>An admin's verdict on a game they end.</summary>
/// <param name="EndKind">How the game ends: <c>Aborted</c> — no result, as no body means; <c>Draw</c>; or <c>Decided</c>,
/// with <c>winnerId</c> awarded the win.</param>
/// <param name="WinnerId">The participant awarded the win with <c>Decided</c>; none with the others.</param>
public sealed record ForceFinishRequest(GameEndKind? EndKind = null, Guid? WinnerId = null);
