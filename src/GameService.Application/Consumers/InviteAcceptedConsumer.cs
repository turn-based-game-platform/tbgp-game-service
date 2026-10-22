using System.Text.Json;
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
/// The invite's ProposedConfig carries the game type and its config (e.g. board size).
/// </summary>
public sealed class InviteAcceptedConsumer(IGameSessionRepository sessionRepo) : IConsumer<InviteAcceptedEvent>
{
    public async Task Consume(ConsumeContext<InviteAcceptedEvent> context)
    {
        var msg = context.Message;

        var (gameType, configJson) = ResolveGame(msg.ProposedConfig, msg.InviterId, msg.InviteeId);

        var session = GameSession.CreateFromInvite(
            msg.InviteId,
            gameType,
            configJson,
            msg.InviterId,
            msg.InviteeId);

        await sessionRepo.AddAsync(session, context.CancellationToken);
        await sessionRepo.SaveChangesAsync(context.CancellationToken);
    }

    /// <summary>
    /// Reads gameType + config from the invite's ProposedConfig. Defaults to the stub
    /// game. For Tic-Tac-Toe, the inviter is X (moves first) and the invitee is O.
    /// </summary>
    private static (string GameType, string ConfigJson) ResolveGame(string proposedConfig, Guid inviterId, Guid inviteeId)
    {
        var gameType = StubGameProcessor.GameTypeKey;
        var configJson = "{}";

        if (!string.IsNullOrWhiteSpace(proposedConfig) && proposedConfig != "{}")
        {
            try
            {
                using var doc = JsonDocument.Parse(proposedConfig);
                var root = doc.RootElement;

                if (root.TryGetProperty("gameType", out var gt) && gt.ValueKind == JsonValueKind.String)
                {
                    gameType = gt.GetString()!;
                }

                if (gameType == TicTacToeProcessor.GameTypeKey)
                {
                    var boardSize = root.TryGetProperty("boardSize", out var bs) ? bs.GetInt32() : 3;
                    configJson = JsonSerializer.Serialize(new
                    {
                        boardSize,
                        xPlayerId = inviterId,
                        oPlayerId = inviteeId
                    });
                }
            }
            catch (JsonException)
            {
                // Fall back to stub on malformed config.
                gameType = StubGameProcessor.GameTypeKey;
                configJson = "{}";
            }
        }

        return (gameType, configJson);
    }
}
