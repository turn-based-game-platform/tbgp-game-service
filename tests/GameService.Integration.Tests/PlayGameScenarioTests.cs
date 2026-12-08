using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Caching;
using Platform.Shared.Infrastructure;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Kernel.Primitives;
using Platform.Shared.Testing;
using Platform.Shared.Web;
using TurnBasedGame.GameService.Application.Commands.ForceFinish;
using TurnBasedGame.GameService.Application.Commands.MakeTurn;
using TurnBasedGame.GameService.Application.Commands.Rollback;
using TurnBasedGame.GameService.Application.Queries.GetSession;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Errors;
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
public sealed class PlayGameScenarioTests
{
    private ServiceProvider _provider = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = SharedTestInfrastructure.ConnectionString,
                ["ConnectionStrings:redis"] = SharedTestInfrastructure.RedisConnectionString
            })
            .Build();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddPlatformJson();
        services.AddGameInfrastructure(configuration);
        services.AddPlatformRedisCache(configuration);
        services.AddScoped<ICurrentUserProvider, TestCurrentUserProvider>();
        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(MakeTurnCommand).Assembly));
        services.AddPlatformBehaviors();

        _provider = services.BuildServiceProvider();

        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        await db.Database.MigrateAsync();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        if (_provider is not null)
        {
            await _provider.DisposeAsync();
        }
    }

    [Test]
    public async Task PlayFullGame_ShouldSwitchTurns_AndFinish()
    {
        TestLog.Arrange("a fresh stub-game session for two players");
        var scope = _provider.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IGameSessionRepository>();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();

        var inviterId = Guid.CreateVersion7();
        var inviteeId = Guid.CreateVersion7();

        // Create session (as InviteAcceptedConsumer would).
        var session = GameSession.CreateFromInvite(new StubGameProcessor(), Guid.CreateVersion7(), EmptyJson.Object, inviterId, inviteeId, DateTime.UtcNow);
        await repo.AddAsync(session, CancellationToken.None);
        await db.SaveChangesAsync();

        TestLog.Act("inviter ends turn, invitee ends turn, inviter finishes");
        // Inviter makes the first turn (EndTurn) → invitee's turn.
        var turn1 = await mediator.Send(new MakeTurnCommand(session.Id, inviterId, TurnAction.EndTurn));
        turn1.IsSuccess.Should().BeTrue();

        // Invitee ends turn → back to inviter.
        var turn2 = await mediator.Send(new MakeTurnCommand(session.Id, inviteeId, TurnAction.EndTurn));
        turn2.IsSuccess.Should().BeTrue();

        // Inviter finishes the game.
        var finish = await mediator.Send(new MakeTurnCommand(session.Id, inviterId, TurnAction.Finish));
        finish.IsSuccess.Should().BeTrue();

        TestLog.Assert("the session is Finished at step 3, with both journals persisted");
        // Verify persisted state.
        var dto = (await mediator.Send(new GetSessionQuery(session.Id, inviterId))).Value;
        dto.Should().NotBeNull();
        dto!.Status.Should().Be(GameSessionStatus.Finished);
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

        var session = GameSession.CreateFromInvite(new StubGameProcessor(), Guid.CreateVersion7(), EmptyJson.Object, inviterId, inviteeId, DateTime.UtcNow);
        await repo.AddAsync(session, CancellationToken.None);
        await db.SaveChangesAsync();

        // It's the inviter's turn; invitee tries to move.
        var result = await mediator.Send(new MakeTurnCommand(session.Id, inviteeId, TurnAction.EndTurn));

        result.IsSuccess.Should().BeFalse();
        result.Errors[0].Code.Should().Be(DomainErrors.GameSession.NotYourTurnCode);
    }

    [Test]
    public async Task ForceFinish_ShouldTransitionToFinished()
    {
        var scope = _provider.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IGameSessionRepository>();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();

        var inviterId = Guid.CreateVersion7();
        var inviteeId = Guid.CreateVersion7();
        var adminId = Guid.CreateVersion7();

        var session = GameSession.CreateFromInvite(new StubGameProcessor(), Guid.CreateVersion7(), EmptyJson.Object, inviterId, inviteeId, DateTime.UtcNow);
        await repo.AddAsync(session, CancellationToken.None);
        await db.SaveChangesAsync();

        var result = await mediator.Send(new ForceFinishCommand(session.Id, adminId));

        result.IsSuccess.Should().BeTrue();

        var dto = (await mediator.Send(new GetSessionQuery(session.Id, inviterId))).Value;
        dto!.Status.Should().Be(GameSessionStatus.Finished);
        dto.FinishedAtUtc.Should().NotBeNull();

        var stateHistory = await db.SessionStateHistory.Where(s => s.GameSessionId == session.Id).ToListAsync();
        stateHistory.Should().Contain(s => s.TransitionType == SessionTransitionType.ForceFinished);
    }

    [Test]
    public async Task Rollback_InAFreshRequest_ShouldRestoreStepAndTurn_AndReopenFinishedSession()
    {
        var inviterId = Guid.CreateVersion7();
        var inviteeId = Guid.CreateVersion7();
        Guid sessionId;

        // Each block is its own scope (= its own request / DbContext), exactly as in production: the
        // rollback must load the journal from the database, not rely on an aggregate kept in memory.
        using (var scope = _provider.CreateScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IGameSessionRepository>();
            var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
            var session = GameSession.CreateFromInvite(new StubGameProcessor(), Guid.CreateVersion7(), EmptyJson.Object, inviterId, inviteeId, DateTime.UtcNow);
            await repo.AddAsync(session, CancellationToken.None);
            await db.SaveChangesAsync();
            sessionId = session.Id;
        }

        await SendInNewScope(new MakeTurnCommand(sessionId, inviterId, TurnAction.EndTurn)); // step 1 → invitee's turn
        await SendInNewScope(new MakeTurnCommand(sessionId, inviteeId, TurnAction.EndTurn)); // step 2
        await SendInNewScope(new MakeTurnCommand(sessionId, inviterId, TurnAction.Finish));  // step 3 — finished

        var rollback = await SendInNewScope(new RollbackCommand(sessionId, 1));
        rollback.IsSuccess.Should().BeTrue();

        using (var scope = _provider.CreateScope())
        {
            var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
            var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();

            var dto = (await mediator.Send(new GetSessionQuery(sessionId, inviterId))).Value;
            dto!.Status.Should().Be(GameSessionStatus.InProgress, "rollback re-opens a finished session");
            dto.CurrentStepNumber.Should().Be(1);
            dto.CurrentTurnParticipantId.Should().Be(inviteeId, "after step 1 it was the invitee's turn");
            dto.EndKind.Should().BeNull("the outcome of the re-opened game is cleared");

            // Journal entries beyond step 1 are superseded — persisted, not just in memory.
            var turnHistory = await db.TurnHistory.Where(t => t.GameSessionId == sessionId).ToListAsync();
            turnHistory.Where(t => t.StepNumber > 1).Should().NotBeEmpty().And.OnlyContain(t => t.IsSuperseded);
            turnHistory.Single(t => t.StepNumber == 1).IsSuperseded.Should().BeFalse();
        }
    }

    private async Task<Result> SendInNewScope(IRequest<Result> command)
    {
        using var scope = _provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMediator>().Send(command);
    }
}

/// <summary>
/// Test stub for the audit interceptor's current-user dependency.
/// </summary>
internal sealed class TestCurrentUserProvider : ICurrentUserProvider
{
    public string? CurrentUserId => null;
}
