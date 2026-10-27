using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Platform.Shared.Infrastructure;
using Platform.Shared.Infrastructure.Persistence;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;
using TurnBasedGame.GameService.Infrastructure.Data;
using TurnBasedGame.GameService.Infrastructure.Games;
using TurnBasedGame.GameService.Infrastructure.Messaging;
using TurnBasedGame.GameService.Infrastructure.Persistence;
using TurnBasedGame.GameService.Infrastructure.Repositories;

namespace TurnBasedGame.GameService.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddGameInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is required.");

        services.AddPlatformDbContext<GameDbContext>(connectionString);
        services.AddPlatformInfrastructure();
        services.AddScoped<IDomainEventMapper, GameDomainEventMapper>();
        services.AddScoped<IStateHistoryWriter, GameStateHistoryWriter>();

        services.AddScoped<IGameSessionRepository, GameSessionRepository>();
        services.AddScoped<ITurnHistoryRepository, TurnHistoryRepository>();

        // Game processors (plugins). Add new game types here. They (de)serialize with the platform JSON
        // policy — the JsonSerializerOptions registered by AddPlatformJson; deliberately no fallback here,
        // so a composition root that forgot AddPlatformJson fails fast instead of drifting.
        services.AddSingleton<IGameProcessor, StubGameProcessor>();
        services.AddSingleton<IGameProcessor, TicTacToeProcessor>();
        services.AddSingleton<IGameProcessor, BattleshipProcessor>();
        services.AddSingleton<IGameProcessor, ReversiProcessor>();
        services.AddSingleton<IGameProcessorRegistry, GameProcessorRegistry>();

        return services;
    }
}
