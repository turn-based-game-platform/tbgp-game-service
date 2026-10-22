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
    /// Configures MassTransit with RabbitMQ and the EF Core transactional outbox
    /// (Bus Outbox). Publishes session events via <c>IPublishEndpoint</c> (routed by
    /// message type) and consumes <c>InviteAcceptedEvent</c> to create a GameSession.
    /// </summary>
    public static IServiceCollection AddGameMessaging(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var rabbitMqHost = configuration["RabbitMQ:Host"] ?? "localhost";

        services.AddPlatformMassTransit<GameDbContext>(
            rabbitMqHost,
            cfg => cfg.AddConsumer<InviteAcceptedConsumer>());

        return services;
    }
}
