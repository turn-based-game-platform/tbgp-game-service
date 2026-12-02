using FluentAssertions;
using MassTransit;
using MassTransit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using TurnBasedGame.Contracts.ChatService;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Testing;
using Platform.Shared.Web;
using TurnBasedGame.GameService.Application.Logging;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Infrastructure;
using TurnBasedGame.GameService.Infrastructure.Data;
using TurnBasedGame.GameService.Infrastructure.Messaging;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// Verifies the InviteAcceptedConsumer path (in-memory bus + real PostgreSQL):
/// publishing chat-service.invite-accepted creates and persists a GameSession.
/// </summary>
[TestFixture]
public sealed class InviteAcceptedConsumerTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero));
    private ServiceProvider _provider = null!;
    private ITestHarness _harness = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = SharedTestInfrastructure.ConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging(logging => logging.AddFakeLogging());
        services.AddSingleton<IConfiguration>(configuration);
        services.AddPlatformJson();
        services.AddGameInfrastructure(configuration);
        services.AddSingleton<TimeProvider>(_clock);
        services.AddScoped<ICurrentUserProvider, TestCurrentUserProvider>();
        services.AddMassTransitTestHarness(cfg => cfg.AddConsumer<InviteAcceptedConsumer>());

        _provider = services.BuildServiceProvider(true);

        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        await db.Database.MigrateAsync();

        // Start the harness once for the whole fixture (start/stop per test is racy).
        _harness = _provider.GetRequiredService<ITestHarness>();
        await _harness.Start();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        if (_harness is not null)
        {
            await _harness.Stop();
        }

        if (_provider is not null)
        {
            await _provider.DisposeAsync();
        }
    }

    [Test]
    public async Task InviteAccepted_ShouldCreateAndPersistGameSession()
    {
        var inviterId = Guid.CreateVersion7();
        var inviteeId = Guid.CreateVersion7();
        var inviteId = Guid.CreateVersion7();

        await _harness.Bus.Publish(new InviteAcceptedEvent
        {
            EventId = Guid.CreateVersion7(),
            OccurredAtUtc = DateTime.UtcNow,
            CorrelationId = Guid.CreateVersion7(),
            InviteId = inviteId,
            ConversationId = Guid.CreateVersion7(),
            InviterId = inviterId,
            InviteeId = inviteeId,
            ProposedConfig = "{}"
        });

        // Wait for the consumer to persist the session (poll the DB, don't rely on
        // Consumed.Any which accumulates across tests on a shared harness).
        var session = await WaitForSessionAsync(inviteId, TimeSpan.FromSeconds(10));

        session.Should().NotBeNull("the consumer should persist a GameSession for the accepted invite");
        session!.Status.Should().Be(GameSessionStatus.InProgress);
        session.Participants.Should().HaveCount(2);
        session.Participants.Select(p => p.PlayerId).Should().Contain(new[] { inviterId, inviteeId });
        session.CurrentTurnParticipantId.Should().Be(inviterId, "the inviter moves first");
    }

    [Test]
    public async Task InviteAccepted_ShouldStartTheSessionAtTheServicesClock()
    {
        var inviteId = Guid.CreateVersion7();
        var now = _clock.GetUtcNow().UtcDateTime;

        TestLog.Act("an accepted invite arrives");
        await _harness.Bus.Publish(new InviteAcceptedEvent
        {
            EventId = Guid.CreateVersion7(),
            OccurredAtUtc = DateTime.UtcNow,
            CorrelationId = Guid.CreateVersion7(),
            InviteId = inviteId,
            ConversationId = Guid.CreateVersion7(),
            InviterId = Guid.CreateVersion7(),
            InviteeId = Guid.CreateVersion7(),
            ProposedConfig = "{}"
        });
        var session = await WaitForSessionAsync(inviteId, TimeSpan.FromSeconds(10));

        TestLog.Assert("created and started at the clock's now, not the machine's");
        session.Should().NotBeNull();
        session!.CreatedAtUtc.Should().Be(now);
        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        (await db.SessionStateHistory.SingleAsync(s => s.GameSessionId == session.Id)).OccurredAtUtc.Should().Be(now);
    }

    [Test]
    public async Task InviteAccepted_WithTicTacToeConfig_ShouldCreateTicTacToeSession()
    {
        var inviterId = Guid.CreateVersion7();
        var inviteeId = Guid.CreateVersion7();
        var inviteId = Guid.CreateVersion7();

        await _harness.Bus.Publish(new InviteAcceptedEvent
        {
            EventId = Guid.CreateVersion7(),
            OccurredAtUtc = DateTime.UtcNow,
            CorrelationId = Guid.CreateVersion7(),
            InviteId = inviteId,
            ConversationId = Guid.CreateVersion7(),
            InviterId = inviterId,
            InviteeId = inviteeId,
            ProposedConfig = """{"gameType":"tictactoe","boardSize":3}"""
        });

        var session = await WaitForSessionAsync(inviteId, TimeSpan.FromSeconds(10));

        session.Should().NotBeNull();
        session!.GameType.Should().Be(TicTacToeProcessor.GameTypeKey);
        // The processor built the config from the proposal + seats: the inviter plays X.
        session.ConfigJson.GetProperty("boardSize").GetInt32().Should().Be(3);
        session.ConfigJson.GetProperty("xPlayerId").GetGuid().Should().Be(inviterId);
        session.ConfigJson.GetProperty("oPlayerId").GetGuid().Should().Be(inviteeId);
        session.Status.Should().Be(GameSessionStatus.InProgress);
    }

    [Test]
    public async Task InviteAccepted_WithBattleship_ShouldCreateTheSessionInSetup()
    {
        var inviteId = Guid.CreateVersion7();

        await _harness.Bus.Publish(new InviteAcceptedEvent
        {
            EventId = Guid.CreateVersion7(),
            OccurredAtUtc = DateTime.UtcNow,
            CorrelationId = Guid.CreateVersion7(),
            InviteId = inviteId,
            ConversationId = Guid.CreateVersion7(),
            InviterId = Guid.CreateVersion7(),
            InviteeId = Guid.CreateVersion7(),
            ProposedConfig = """{"gameType":"battleship","boardSize":12}"""
        });

        var session = await WaitForSessionAsync(inviteId, TimeSpan.FromSeconds(10));

        session.Should().NotBeNull();
        session!.GameType.Should().Be(BattleshipProcessor.GameTypeKey);
        session.Status.Should().Be(GameSessionStatus.Setup, "the players must place their fleets first");
        session.ConfigJson.GetProperty("boardSize").GetInt32().Should().Be(12);
    }

    [Test]
    public async Task TheSameAcceptedInviteTwice_ShouldCreateOneSession()
    {
        TestLog.Arrange("one accepted invite, published twice as two distinct events (as a re-published event would be)");
        var inviteId = Guid.CreateVersion7();
        InviteAcceptedEvent Acceptance() => new()
        {
            EventId = Guid.CreateVersion7(),
            OccurredAtUtc = DateTime.UtcNow,
            CorrelationId = Guid.CreateVersion7(),
            InviteId = inviteId,
            ConversationId = Guid.CreateVersion7(),
            InviterId = Guid.CreateVersion7(),
            InviteeId = Guid.CreateVersion7(),
            ProposedConfig = "{}"
        };

        TestLog.Act("deliver both");
        await _harness.Bus.Publish(Acceptance());
        (await WaitForSessionAsync(inviteId, TimeSpan.FromSeconds(10))).Should().NotBeNull();
        var second = Acceptance();
        await _harness.Bus.Publish(second);
        (await _harness.Consumed.Any<InviteAcceptedEvent>(c => c.Context.Message.EventId == second.EventId && c.Exception is null))
            .Should().BeTrue("the second delivery was consumed, not dropped");

        TestLog.Assert("one session exists for the invite, and one game started");
        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        (await db.GameSessions.CountAsync(s => s.OriginId == inviteId)).Should().Be(1, "the invite is the business key of the session");
        var sessionId = (await db.GameSessions.SingleAsync(s => s.OriginId == inviteId)).Id.ToString();
        _provider.GetFakeLogCollector().GetSnapshot()
            .Where(record => record.Id.Name == nameof(GameLog.GameStarted)
                && record.StructuredState!.Contains(new KeyValuePair<string, string?>("SessionId", sessionId)))
            .Should().ContainSingle();
    }

    [TestCase("not json", ProposalErrors.Malformed)]
    [TestCase("""["tictactoe"]""", ProposalErrors.Malformed)]
    [TestCase("""{"gameType":7}""", ProposalErrors.Malformed)]
    [TestCase("""{"gameType":"chess"}""", ProposalErrors.UnknownGame)]
    [TestCase("""{"gameType":"battleship","boardSize":50}""", BattleshipErrors.InvalidConfig)]
    [TestCase("""{"gameType":"reversi","boardSize":"large"}""", ReversiErrors.InvalidConfig)]
    public async Task InviteAccepted_WithAProposalNoGameTakes_ShouldBeRefused_NotSubstituted(string proposal, string code)
    {
        TestLog.Arrange("an accepted invite whose proposal no game can be created from");
        var acceptance = new InviteAcceptedEvent
        {
            EventId = Guid.CreateVersion7(),
            OccurredAtUtc = DateTime.UtcNow,
            CorrelationId = Guid.CreateVersion7(),
            InviteId = Guid.CreateVersion7(),
            ConversationId = Guid.CreateVersion7(),
            InviterId = Guid.CreateVersion7(),
            InviteeId = Guid.CreateVersion7(),
            ProposedConfig = proposal
        };

        await DeliverAndExpectARefusalAsync(acceptance, code);
    }

    [Test]
    public async Task InviteAccepted_WhoseInviterIsItsInvitee_ShouldBeRefused_NotRetried()
    {
        TestLog.Arrange("an accepted invite whose inviter is its invitee");
        var player = Guid.CreateVersion7();
        var acceptance = new InviteAcceptedEvent
        {
            EventId = Guid.CreateVersion7(),
            OccurredAtUtc = DateTime.UtcNow,
            CorrelationId = Guid.CreateVersion7(),
            InviteId = Guid.CreateVersion7(),
            ConversationId = Guid.CreateVersion7(),
            InviterId = player,
            InviteeId = player,
            ProposedConfig = "{}"
        };

        await DeliverAndExpectARefusalAsync(acceptance, ProposalErrors.PlayerSeatedTwice);
    }

    private async Task DeliverAndExpectARefusalAsync(InviteAcceptedEvent acceptance, string code)
    {
        TestLog.Act("deliver it");
        await _harness.Bus.Publish(acceptance);
        var consumed = await WaitForConsumedAsync(acceptance.EventId, TimeSpan.FromSeconds(10));

        TestLog.Assert("consumed without a fault (no retries, no error queue), no game — not a stub, not a default — and the refusal logged");
        consumed.Should().NotBeNull("the consumer took the message");
        consumed!.Exception.Should().BeNull();
        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        (await db.GameSessions.AnyAsync(s => s.OriginId == acceptance.InviteId)).Should().BeFalse();
        _provider.GetFakeLogCollector().GetSnapshot()
            .Where(record => record.Level == LogLevel.Warning
                && record.StructuredState!.Contains(new KeyValuePair<string, string?>("InviteId", acceptance.InviteId.ToString()))
                && record.StructuredState!.Contains(new KeyValuePair<string, string?>("ErrorCode", code)))
            .Should().ContainSingle();
    }

    // Polled, not the harness's Any: on a harness shared by the fixture, Any answers at once once the bus has been idle.
    private async Task<IReceivedMessage<InviteAcceptedEvent>?> WaitForConsumedAsync(Guid eventId, TimeSpan timeout)
    {
        IReceivedMessage<InviteAcceptedEvent>? consumed = null;
        await Eventually.TrueAsync(
            () => (consumed = _harness.Consumed.Select<InviteAcceptedEvent>(c => c.Context.Message.EventId == eventId).FirstOrDefault()) is not null,
            timeout);
        return consumed;
    }

    private async Task<GameSession?> WaitForSessionAsync(Guid inviteId, TimeSpan timeout)
    {
        GameSession? session = null;
        await Eventually.TrueAsync(async () =>
        {
            using var scope = _provider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
            session = await db.GameSessions
                .Include(s => s.Participants)
                .FirstOrDefaultAsync(s => s.OriginId == inviteId);
            return session is not null;
        }, timeout);
        return session;
    }
}
