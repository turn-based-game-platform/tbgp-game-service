using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TurnBasedGame.Contracts.ChatService;
using TurnBasedGame.Contracts.GameService;
using Platform.Shared.Messaging;
using TurnBasedGame.GameService.Infrastructure.Data;
using TurnBasedGame.GameService.Infrastructure.Messaging;

namespace TurnBasedGame.GameService.Infrastructure;

public static class MessagingServiceCollectionExtensions
{
    /// <summary>
    /// Configures MassTransit with RabbitMQ and the EF Core transactional outbox
    /// (Bus Outbox). Publishes session events via <c>IPublishEndpoint</c> (routed by
    /// message type) and consumes <c>InviteAcceptedEvent</c> to create a GameSession. The broker is
    /// <c>RabbitMQ:Host</c>, required.
    /// </summary>
    public static IServiceCollection AddGameMessaging(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddPlatformMassTransit<GameDbContext>(
            configuration,
            cfg => cfg.AddConsumer<InviteAcceptedConsumer>());

        return services;
    }
}
