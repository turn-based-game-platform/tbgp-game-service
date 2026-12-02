using System.Text.Json;
using MassTransit;
using Microsoft.Extensions.Logging;
using Platform.Shared.Kernel.Primitives;
using TurnBasedGame.Contracts.ChatService;
using TurnBasedGame.GameService.Application.Logging;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Infrastructure.Messaging;

/// <summary>
/// Consumes <c>chat-service.invite-accepted</c> and creates a GameSession with the two participants.
/// The invite's ProposedConfig selects the game (<c>gameType</c>, default the stub) and carries the
/// initiator's options; the game's processor turns them into the creation config. The aggregate raises
/// GameSessionStarted when the game starts — at once, or for a game with a setup phase when the last setup
/// arrives — and it leaves through the outbox. Idempotent by the invite: one accepted invite creates one
/// session, however often it is delivered. A proposal no game can be created from — not a JSON object, an unknown game,
/// options the game refuses, one player on both seats — creates none and is logged as refused
/// (<see cref="GameLog.ProposalRefused"/>), never replaced by another game or the defaults. It lives with the bus, in the infrastructure: the application
/// layer knows no broker.
/// </summary>
public sealed class InviteAcceptedConsumer(
    IGameSessionRepository sessionRepo,
    GameDbContext db,
    IGameProcessorRegistry processorRegistry,
    TimeProvider clock,
    ILogger<InviteAcceptedConsumer> logger) : IConsumer<InviteAcceptedEvent>
{
    public async Task Consume(ConsumeContext<InviteAcceptedEvent> context)
    {
        var msg = context.Message;

        // At-least-once delivery: the same acceptance can arrive again (a redelivery, or a re-published event
        // with a new message id that the inbox cannot recognize). The invite is the business key — a session
        // already created from it means this delivery is done. Two racing deliveries both pass this check; the
        // unique (origin type, origin id) index refuses the second insert, and its retry stops here.
        if (await sessionRepo.ExistsForOriginAsync(GameSessionOriginType.Invite, msg.InviteId, context.CancellationToken))
        {
            return;
        }

        // A proposal no game can be created from is refused, never replaced by another game or the defaults. The refusal
        // is final — a redelivery would be refused the same way — so the message is consumed, not retried; until the
        // lobby checks a proposal before it is accepted, the refusal is the log line.
        if (ReadProposal(msg.ProposedConfig) is not { } proposal || GameTypeOf(proposal) is not { } gameType)
        {
            GameLog.ProposalRefused(logger, msg.InviteId, ProposalErrors.Malformed);
            return;
        }

        if (!processorRegistry.TryGet(gameType, out var processor))
        {
            GameLog.ProposalRefused(logger, msg.InviteId, ProposalErrors.UnknownGame);
            return;
        }

        GameSession session;
        try
        {
            session = GameSession.CreateFromInvite(
                processor, msg.InviteId, proposal, msg.InviterId, msg.InviteeId, clock.GetUtcNow().UtcDateTime);
        }
        catch (DomainException refusal)
        {
            // The game refused its options (a size it cannot be played on, options that cannot be read, the seats), or the
            // inviter is the invitee — a seat the database would refuse at the save, and a retry would never change.
            GameLog.ProposalRefused(logger, msg.InviteId, refusal.ErrorCode);
            return;
        }

        // A consumer is no command, so no pipeline saves for it: its unit of work is the context's one save.
        await sessionRepo.AddAsync(session, context.CancellationToken);
        await db.SaveChangesAsync(context.CancellationToken);

        // A game with a setup phase starts later, when the last player's setup arrives.
        if (session.Status == GameSessionStatus.InProgress)
        {
            GameLog.GameStarted(logger, session.Id, session.GameType);
        }
    }

    /// <summary>
    /// The one place the proposal arrives as text (this chat contract predates the structured boundary
    /// and is replaced by the game-lobby flow). Parsed once, here, at the bus edge: none is the stub game with no
    /// options; one that is not a JSON object is null — refused.
    /// </summary>
    private static JsonElement? ReadProposal(string proposedConfig)
    {
        if (string.IsNullOrWhiteSpace(proposedConfig))
        {
            return EmptyJson.Object;
        }

        try
        {
            using var document = JsonDocument.Parse(proposedConfig);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The proposed game: none named is the stub; a <c>gameType</c> that is not a string is null — refused.</summary>
    private static string? GameTypeOf(JsonElement proposal)
    {
        if (!proposal.TryGetProperty("gameType", out var gameType))
        {
            return StubGameProcessor.GameTypeKey;
        }

        return gameType.ValueKind == JsonValueKind.String ? gameType.GetString() : null;
    }
}
