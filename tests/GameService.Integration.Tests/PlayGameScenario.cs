using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Infrastructure;
using Platform.Shared.Kernel.Abstractions;
using Testcontainers.PostgreSql;
using TurnBasedGame.GameService.Application.Commands.MakeTurn;
using TurnBasedGame.GameService.Application.Queries.GetSession;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;
using TurnBasedGame.GameService.Infrastructure;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// End-to-end (no web, no RabbitMQ): create a session, play a full game via MediatR
/// commands, and verify state transitions and history persist to PostgreSQL.
/// </summary>
[TestFixture]
public sealed class PlayGameScenario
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

        var services = new ServiceCollection();
        services.AddLogging();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = _container.GetConnectionString()
            })
            .Build();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddGameInfrastructure(configuration);
        services.AddScoped<ICurrentUserProvider, TestCurrentUserProvider>();
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(MakeTurnCommand).Assembly));
        services.AddPlatformBehaviors();

        _provider = services.BuildServiceProvider();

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
    public async Task PlayFullGame_ShouldSwitchTurns_AndFinish()
    {
        var scope = _provider.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IGameSessionRepository>();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();

        var inviterId = Guid.CreateVersion7();
        var inviteeId = Guid.CreateVersion7();

        // Create session (as InviteAcceptedConsumer would).
        var session = GameSession.CreateFromInvite(Guid.CreateVersion7(), StubGameProcessor.GameTypeKey, "{}", inviterId, inviteeId);
        await repo.AddAsync(session, CancellationToken.None);
        await db.SaveChangesAsync();

        // Inviter makes the first turn (EndTurn) → invitee's turn.
        var turn1 = await mediator.Send(new MakeTurnCommand(session.Id, inviterId, TurnAction.EndTurn));
        turn1.IsSuccess.Should().BeTrue();

        // Invitee ends turn → back to inviter.
        var turn2 = await mediator.Send(new MakeTurnCommand(session.Id, inviteeId, TurnAction.EndTurn));
        turn2.IsSuccess.Should().BeTrue();

        // Inviter finishes the game.
        var finish = await mediator.Send(new MakeTurnCommand(session.Id, inviterId, TurnAction.Finish));
        finish.IsSuccess.Should().BeTrue();

        // Verify persisted state.
        var dto = await mediator.Send(new GetSessionQuery(session.Id));
        dto.Should().NotBeNull();
        dto!.Status.Should().Be("Finished");
        dto.CurrentStepNumber.Should().Be(3);
        dto.FinishedAtUtc.Should().NotBeNull();

        // Verify the turn and state journals were persisted (not just held in memory).
        var turnHistory = await db.TurnHistory.Where(t => t.GameSessionId == session.Id).ToListAsync();
        turnHistory.Should().HaveCount(3);
        turnHistory.Select(t => t.StepNumber).Should().BeEquivalentTo(new[] { 1, 2, 3 });

        var stateHistory = await db.SessionStateHistory.Where(s => s.GameSessionId == session.Id).ToListAsync();
        stateHistory.Should().NotBeEmpty();
        stateHistory.Should().Contain(s => s.ToStatus == GameSessionStatus.Finished);
    }

    [Test]
    public async Task MakeTurn_NotYourTurn_ShouldReturnConflict()
    {
        var scope = _provider.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IGameSessionRepository>();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();

        var inviterId = Guid.CreateVersion7();
        var inviteeId = Guid.CreateVersion7();

        var session = GameSession.CreateFromInvite(Guid.CreateVersion7(), StubGameProcessor.GameTypeKey, "{}", inviterId, inviteeId);
        await repo.AddAsync(session, CancellationToken.None);
        await db.SaveChangesAsync();

        // It's the inviter's turn; invitee tries to move.
        var result = await mediator.Send(new MakeTurnCommand(session.Id, inviteeId, TurnAction.EndTurn));

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be("GameSession.NotYourTurn");
    }
}

/// <summary>
/// Test stub for the audit interceptor's current-user dependency.
/// </summary>
internal sealed class TestCurrentUserProvider : ICurrentUserProvider
{
    public string? CurrentUserId => null;
}