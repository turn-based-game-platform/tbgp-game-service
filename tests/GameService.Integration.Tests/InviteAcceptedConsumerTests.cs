using FluentAssertions;
using MassTransit;
using MassTransit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Contracts.ChatService;
using Platform.Shared.Infrastructure;
using Platform.Shared.Kernel.Abstractions;
using Testcontainers.PostgreSql;
using TurnBasedGame.GameService.Application.Consumers;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Infrastructure;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// Verifies the InviteAcceptedConsumer path (in-memory bus + real PostgreSQL):
/// publishing chat-service.invite-accepted creates and persists a GameSession.
/// </summary>
[TestFixture]
public sealed class InviteAcceptedConsumerTests
{
    private PostgreSqlContainer _container = null!;
    private ServiceProvider _provider = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _container = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("game_service")
            .WithUsername("game_service_user")
            .WithPassword("test")
            .Build();

        await _container.StartAsync();

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = _container.GetConnectionString()
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddGameInfrastructure(configuration);
        services.AddScoped<ICurrentUserProvider, TestCurrentUserProvider>();
        services.AddMassTransitTestHarness(cfg => cfg.AddConsumer<InviteAcceptedConsumer>());

        _provider = services.BuildServiceProvider(true);

        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        await db.Database.EnsureCreatedAsync();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        if (_provider is not null)
            await _provider.DisposeAsync();
        if (_container is not null)
            await _container.DisposeAsync();
    }

    [Test]
    public async Task InviteAccepted_ShouldCreateAndPersistGameSession()
    {
        var harness = _provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        var inviterId = Guid.CreateVersion7();
        var inviteeId = Guid.CreateVersion7();
        var inviteId = Guid.CreateVersion7();

        await harness.Bus.Publish(new InviteAcceptedEvent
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

        Assert.That(await harness.Consumed.Any<InviteAcceptedEvent>(), Is.True);

        // The consumer persists the session via the repository.
        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        var session = await db.GameSessions
            .Include(s => s.Participants)
            .FirstOrDefaultAsync(s => s.OriginId == inviteId);

        session.Should().NotBeNull("the consumer should persist a GameSession for the accepted invite");
        session!.Status.Should().Be(GameSessionStatus.InProgress);
        session.Participants.Should().HaveCount(2);
        session.Participants.Select(p => p.PlayerId).Should().Contain(new[] { inviterId, inviteeId });
        session.CurrentTurnParticipantId.Should().Be(inviterId, "the inviter moves first");

        await harness.Stop();
    }

    [Test]
    public async Task InviteAccepted_WithTicTacToeConfig_ShouldCreateTicTacToeSession()
    {
        var harness = _provider.GetRequiredService<ITestHarness>();
        await harness.Start();

        var inviterId = Guid.CreateVersion7();
        var inviteeId = Guid.CreateVersion7();
        var inviteId = Guid.CreateVersion7();

        await harness.Bus.Publish(new InviteAcceptedEvent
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

        Assert.That(await harness.Consumed.Any<InviteAcceptedEvent>(), Is.True);

        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        var session = await db.GameSessions.FirstOrDefaultAsync(s => s.OriginId == inviteId);

        session.Should().NotBeNull();
        session!.GameType.Should().Be(TicTacToeProcessor.GameTypeKey);
        session.ConfigJson.Should().Contain("xPlayerId");

        await harness.Stop();
    }
}