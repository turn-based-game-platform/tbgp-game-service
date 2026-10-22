namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Resolves a game processor by its type key. Implemented in Infrastructure (DI),
/// so the Application layer can look up the right processor for a session's GameType.
/// </summary>
public interface IGameProcessorRegistry
{
    IGameProcessor Get(string gameType);
}
