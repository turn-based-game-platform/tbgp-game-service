using MassTransit;
using Platform.Shared.Contracts.ChatService;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Consumers;

/// <summary>
/// Consumes <c>chat-service.invite-accepted</c> and creates a GameSession with the
/// two participants. The session starts immediately (both players known). The
/// GameSessionStarted event is raised by the aggregate and published via Outbox.
/// </summary>
public sealed class InviteAcceptedConsumer(IGameSessionRepository sessionRepo) : IConsumer<InviteAcceptedEvent>
{
    public async Task Consume(ConsumeContext<InviteAcceptedEvent> context)
    {
        var msg = context.Message;

        var session = GameSession.CreateFromInvite(
            msg.InviteId,
            StubGameProcessor.GameTypeKey,
            msg.InviterId,
            msg.InviteeId);

        await sessionRepo.AddAsync(session, context.CancellationToken);
    }
}