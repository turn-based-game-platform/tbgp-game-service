using System.Diagnostics.CodeAnalysis;

namespace TurnBasedGame.GameService.Domain.Games;

/// <summary>
/// Resolves a game processor by its type key. Implemented in Infrastructure (DI),
/// so the Application layer can look up the right processor for a session's GameType.
/// </summary>
public interface IGameProcessorRegistry
{
    /// <summary>The processor of a game that exists — a session's own type; an unknown one is a fault.</summary>
    IGameProcessor Get(string gameType);

    /// <summary>The processor of a proposed game, or false when no game of that type is registered.</summary>
    bool TryGet(string gameType, [NotNullWhen(true)] out IGameProcessor? processor);
}
