using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Platform.Shared.Contracts.ChatService;
using Platform.Shared.Contracts.GameService;
using Platform.Shared.Messaging;
using TurnBasedGame.GameService.Application.Consumers;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Infrastructure;

public static class MessagingServiceCollectionExtensions
{
    /// <summary>
    /// Configures MassTransit with the EF Core transactional outbox (Bus Outbox) and
    /// a Kafka rider: 3 producers (session started / turn made / session finished)
    /// and 1 consumer (InviteAccepted → create GameSession).
    /// </summary>
    public static IServiceCollection AddGameMessaging(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var kafkaBootstrapServers = configuration["Kafka:BootstrapServers"] ?? "localhost:9092";

        services.AddPlatformMassTransit<GameDbContext>(
            kafkaBootstrapServers,
            "game-service",
            rider =>
            {
                rider.AddProducer<GameSessionStartedEvent>("game-service.game-session-started");
                rider.AddProducer<GameTurnMadeEvent>("game-service.game-turn-made");
                rider.AddProducer<GameSessionFinishedEvent>("game-service.game-session-finished");
            },
            (ctx, kafka) =>
            {
                kafka.TopicEndpoint<InviteAcceptedEvent>("chat-service.invite-accepted", "game-service",
                    e => e.ConfigureConsumer<InviteAcceptedConsumer>(ctx));
            });

        return services;
    }
}