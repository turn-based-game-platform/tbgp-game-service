using System.Text.Json;
using MassTransit;
using TurnBasedGame.Contracts.ChatService;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;

namespace TurnBasedGame.GameService.Application.Consumers;

/// <summary>
/// Consumes <c>chat-service.invite-accepted</c> and creates a GameSession with the two participants.
/// The invite's ProposedConfig selects the game (<c>gameType</c>, default the stub) and carries the
/// initiator's options; the game's processor turns them into the creation config. The
/// GameSessionStarted event is raised by the aggregate and published via Outbox.
/// </summary>
public sealed class InviteAcceptedConsumer(
    IGameSessionRepository sessionRepo,
    IGameProcessorRegistry processorRegistry) : IConsumer<InviteAcceptedEvent>
{
    public async Task Consume(ConsumeContext<InviteAcceptedEvent> context)
    {
        var msg = context.Message;

        var proposal = ReadProposal(msg.ProposedConfig);
        var processor = processorRegistry.Get(GameTypeOf(proposal));

        var session = GameSession.CreateFromInvite(processor, msg.InviteId, proposal, msg.InviterId, msg.InviteeId);

        await sessionRepo.AddAsync(session, context.CancellationToken);
        await sessionRepo.SaveChangesAsync(context.CancellationToken);
    }

    /// <summary>
    /// The one place the proposal arrives as text (this chat contract predates the structured boundary
    /// and is replaced by the game-lobby flow). Parsed once, here, at the bus edge; a malformed proposal
    /// falls back to the stub game with no options.
    /// </summary>
    private static JsonElement ReadProposal(string proposedConfig)
    {
        if (string.IsNullOrWhiteSpace(proposedConfig))
        {
            return EmptyJson.Object;
        }

        try
        {
            using var document = JsonDocument.Parse(proposedConfig);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : EmptyJson.Object;
        }
        catch (JsonException)
        {
            return EmptyJson.Object;
        }
    }

    private static string GameTypeOf(JsonElement proposal)
        => proposal.TryGetProperty("gameType", out var gameType) && gameType.ValueKind == JsonValueKind.String
            ? gameType.GetString()!
            : StubGameProcessor.GameTypeKey;
}
