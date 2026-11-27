using Microsoft.Extensions.Logging;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Application.Logging;

/// <summary>
/// The game's business events, for operations (source-generated, <c>[LoggerMessage]</c>): a game started, a game ended
/// and how, an admin's force-finish and rollback, an invite's game proposal refused. A line names the session (or the
/// invite) by id; who acted is the request's own
/// <c>UserId</c>, which the platform's log enricher adds to every line of a request; that the command went through is
/// the platform's own line (<c>LoggingBehavior</c>). No line carries a board or a move. A line is written before the
/// command commits; a commit that fails after it is logged as the command's failure, next in the same trace.
/// </summary>
public static partial class GameLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Game {SessionId} of {GameType} started")]
    public static partial void GameStarted(ILogger logger, Guid sessionId, string gameType);

    [LoggerMessage(Level = LogLevel.Information, Message = "Game {SessionId} of {GameType} ended: {EndKind}")]
    public static partial void GameEnded(ILogger logger, Guid sessionId, string gameType, GameEndKind endKind);

    [LoggerMessage(Level = LogLevel.Information, Message = "Game {SessionId} force-finished by an admin: {EndKind}")]
    public static partial void GameForceFinished(ILogger logger, Guid sessionId, GameEndKind endKind);

    [LoggerMessage(Level = LogLevel.Information, Message = "Game {SessionId} rolled back to step {StepNumber}")]
    public static partial void GameRolledBack(ILogger logger, Guid sessionId, int stepNumber);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Invite {InviteId}'s game proposal refused: {ErrorCode}; no game created")]
    public static partial void ProposalRefused(ILogger logger, Guid inviteId, string errorCode);
}
