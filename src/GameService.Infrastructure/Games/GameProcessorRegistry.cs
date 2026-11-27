using System.Diagnostics.CodeAnalysis;
using TurnBasedGame.GameService.Domain.Games;

namespace TurnBasedGame.GameService.Infrastructure.Games;

/// <summary>
/// Resolves a game processor by its type key. Processors are registered in DI and looked up here: a session's own
/// type that is unknown throws a descriptive error (a fault), a proposed one is asked for with <see cref="TryGet"/>.
/// </summary>
public sealed class GameProcessorRegistry(IEnumerable<IGameProcessor> processors) : IGameProcessorRegistry
{
    private readonly IReadOnlyDictionary<string, IGameProcessor> _processors =
        processors.ToDictionary(p => p.GameType, StringComparer.OrdinalIgnoreCase);

    public IGameProcessor Get(string gameType)
    {
        if (_processors.TryGetValue(gameType, out var processor))
        {
            return processor;
        }

        throw new InvalidOperationException($"No game processor registered for game type '{gameType}'.");
    }

    public bool TryGet(string gameType, [NotNullWhen(true)] out IGameProcessor? processor)
        => _processors.TryGetValue(gameType, out processor);
}
