using Platform.Shared.Kernel.Primitives;

namespace TurnBasedGame.GameService.Domain.Errors;

public static class DomainErrors
{
    public static class GameSession
    {
        public const string NotFoundCode = "GameSession.NotFound";

        /// <summary>
        /// A session that is not there — or is not the caller's: a stranger is answered as for a missing session, on reads
        /// and commands alike, so the answer never tells that a game exists.
        /// </summary>
        public static Error NotFound(Guid sessionId) =>
            new(NotFoundCode, $"Game session '{sessionId}' was not found.",
                new Dictionary<string, object> { ["sessionId"] = sessionId }, DomainErrorKind.NotFound);

        public static Error NotParticipant(Guid sessionId, Guid playerId) =>
            new("GameSession.NotParticipant", $"Player '{playerId}' is not a participant of session '{sessionId}'.",
                new Dictionary<string, object> { ["sessionId"] = sessionId, ["playerId"] = playerId }, DomainErrorKind.Forbidden);

        public static Error NotYourTurn(Guid sessionId, Guid playerId) =>
            new("GameSession.NotYourTurn", $"It is not player '{playerId}'s turn in session '{sessionId}'.",
                new Dictionary<string, object> { ["sessionId"] = sessionId, ["playerId"] = playerId }, DomainErrorKind.Conflict);

        public static Error NotInProgress(Guid sessionId) =>
            new("GameSession.NotInProgress", $"Game session '{sessionId}' is not in progress.",
                new Dictionary<string, object> { ["sessionId"] = sessionId }, DomainErrorKind.Conflict);

        public static Error NotInSetup(Guid sessionId) =>
            new("GameSession.NotInSetup", $"Game session '{sessionId}' is not in the setup phase.",
                new Dictionary<string, object> { ["sessionId"] = sessionId }, DomainErrorKind.Conflict);

        public static Error InvalidTransition(Guid sessionId, string from, string to) =>
            new("GameSession.InvalidTransition", $"Cannot transition session '{sessionId}' from '{from}' to '{to}'.",
                new Dictionary<string, object> { ["sessionId"] = sessionId, ["from"] = from, ["to"] = to }, DomainErrorKind.Conflict);

        public static Error InvalidTargetStep(Guid sessionId, int targetStepNumber) =>
            new("GameSession.InvalidTargetStep", $"Cannot rollback session '{sessionId}' to step {targetStepNumber}.",
                new Dictionary<string, object> { ["sessionId"] = sessionId, ["targetStepNumber"] = targetStepNumber }, DomainErrorKind.Validation);

        public static Error InvalidOutcome(Guid sessionId) =>
            new("GameSession.InvalidOutcome", $"The outcome for session '{sessionId}' must name each participant exactly once.",
                new Dictionary<string, object> { ["sessionId"] = sessionId }, DomainErrorKind.Validation);
    }
}
