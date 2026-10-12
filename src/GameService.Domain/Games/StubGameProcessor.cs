using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// MVP stub game: no rules. EndTurn passes the turn to the next participant
/// (round-robin); Finish ends the session. This is the placeholder processor that
/// will be replaced by real game plugins (Tic-Tac-Toe, Battleship) at final release.
/// </summary>
public sealed class StubGameProcessor : IGameProcessor
{
    public const string GameTypeKey = "stub";

    public string GameType => GameTypeKey;

    public TurnResult ApplyTurn(GameState state, TurnAction action, Guid playerId)
    {
        if (action == TurnAction.Finish)
        {
            return new TurnResult(playerId, IsFinished: true, NewBoardState: state.BoardState);
        }

        // EndTurn: round-robin to the next participant. Board state is unchanged.
        var next = NextParticipant(state.ParticipantIds, playerId);
        return new TurnResult(next, IsFinished: false, NewBoardState: state.BoardState);
    }

    private static Guid NextParticipant(IReadOnlyList<Guid> participantIds, Guid current)
    {
        var index = participantIds.IndexOf(current);
        if (index < 0)
            return participantIds[0];

        return participantIds[(index + 1) % participantIds.Count];
    }
}