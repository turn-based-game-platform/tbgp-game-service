using System.Text.Json;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Technical reference game: no rules. EndTurn passes the turn to the next participant
/// (round-robin); Finish ends the session; any other action — a move among them — is refused, as the
/// game has no moves. It has no shapes of its own (its contract — <c>StubContracts.cs</c> — is its codes), so it needs
/// no JSON options: its config is empty and its state is passed through as-is.
/// </summary>
public sealed class StubGameProcessor : IGameProcessor
{
    public const string GameTypeKey = "stub";

    public string GameType => GameTypeKey;

    public bool RequiresSetup => false;

    public JsonElement CreateConfig(JsonElement proposedConfig, IReadOnlyList<Guid> participantIds) => EmptyJson.Object;

    public SetupResult ApplySetup(GameState state, JsonElement setup, Guid playerId)
        => throw GameRefusal.Conflict(StubErrors.NoSetup, "The stub game has no setup phase.");

    // No hidden information: every player sees the full board.
    public JsonElement GetPlayerView(GameState state, Guid targetPlayerId) => state.BoardState;

    public TurnResult ApplyTurn(GameState state, TurnAction action, Guid playerId)
    {
        if (action.Type == TurnAction.Finish.Type)
        {
            // The stub has no rules, so finishing yields no sporting result.
            return new TurnResult(playerId, IsFinished: true, NewBoardState: state.BoardState, Move: null,
                Outcome: GameOutcome.Aborted(state.ParticipantIds, StubEndReasons.Finished));
        }

        if (action.Type != TurnAction.EndTurn.Type)
        {
            throw GameRefusal.Illegal(StubErrors.InvalidAction, $"Action '{action.Type}' is not supported.");
        }

        var next = NextParticipant(state.ParticipantIds, playerId);
        return new TurnResult(next, IsFinished: false, NewBoardState: state.BoardState, Move: null);
    }

    private static Guid NextParticipant(IReadOnlyList<Guid> participantIds, Guid current)
    {
        for (var i = 0; i < participantIds.Count; i++)
        {
            if (participantIds[i] == current)
            {
                return participantIds[(i + 1) % participantIds.Count];
            }
        }

        return participantIds[0];
    }
}
