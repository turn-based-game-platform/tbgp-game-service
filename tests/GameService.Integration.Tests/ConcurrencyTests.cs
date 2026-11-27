using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Kernel.Abstractions;
using Platform.Shared.Web;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;
using TurnBasedGame.GameService.Infrastructure;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// Optimistic concurrency (PostgreSQL xmin): two contexts load the same session, both
/// make a turn; the second SaveChanges must fail because the row version moved under it.
/// </summary>
[TestFixture]
public sealed class ConcurrencyTests
{
    private ServiceProvider _provider = null!;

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
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddPlatformJson();
        services.AddGameInfrastructure(configuration);
        services.AddScoped<ICurrentUserProvider, TestCurrentUserProvider>();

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
    public async Task ConcurrentTurns_OnSameSession_SecondSaveThrowsConcurrency()
    {
        var inviter = Guid.CreateVersion7();
        var invitee = Guid.CreateVersion7();
        Guid sessionId;

        using (var seedScope = _provider.CreateScope())
        {
            var repo = seedScope.ServiceProvider.GetRequiredService<IGameSessionRepository>();
            var db = seedScope.ServiceProvider.GetRequiredService<GameDbContext>();
            var session = GameSession.CreateFromInvite(
                new StubGameProcessor(), Guid.CreateVersion7(), EmptyJson.Object, inviter, invitee, DateTime.UtcNow);
            await repo.AddAsync(session, CancellationToken.None);
            await db.SaveChangesAsync();
            sessionId = session.Id;
        }

        var processor = new StubGameProcessor();

        using var scopeA = _provider.CreateScope();
        using var scopeB = _provider.CreateScope();
        var dbA = scopeA.ServiceProvider.GetRequiredService<GameDbContext>();
        var dbB = scopeB.ServiceProvider.GetRequiredService<GameDbContext>();

        var sessionA = await dbA.GameSessions.Include(s => s.Participants).FirstAsync(s => s.Id == sessionId);
        var sessionB = await dbB.GameSessions.Include(s => s.Participants).FirstAsync(s => s.Id == sessionId);

        // A moves first and commits — the row's xmin advances.
        sessionA.MakeTurn(processor, inviter, TurnAction.EndTurn, DateTime.UtcNow);
        await dbA.SaveChangesAsync();

        // B acts on its now-stale snapshot — the xmin concurrency token check must fail.
        sessionB.MakeTurn(processor, inviter, TurnAction.EndTurn, DateTime.UtcNow);
        var act = async () => await dbB.SaveChangesAsync();

        await act.Should().ThrowAsync<DbUpdateConcurrencyException>();
    }
}
