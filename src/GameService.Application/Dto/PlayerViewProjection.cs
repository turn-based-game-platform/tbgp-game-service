using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Application.Dto;

/// <summary>
/// The single place a player-facing read projects a session: the raw board is replaced with the
/// processor's per-player view (hidden information stripped — e.g. an opponent's un-hit ships). Every
/// player read goes through here, so no endpoint can hand a player the raw server state.
/// </summary>
public static class PlayerViewProjection
{
    public static GameSessionDto ForPlayer(this GameSessionDto dto, IGameProcessorRegistry processors, Guid playerId)
    {
        var processor = processors.Get(dto.GameType);
        var state = new GameState(
            dto.Id, dto.GameType, dto.Participants.Select(p => p.PlayerId).ToList(),
            dto.CurrentTurnParticipantId ?? Guid.Empty, dto.CurrentStepNumber,
            dto.BoardState, dto.ConfigJson);

        return dto with { BoardState = processor.GetPlayerView(state, playerId) };
    }
}
