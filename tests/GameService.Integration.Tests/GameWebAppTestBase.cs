using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// HTTP harness: boots the real game Api (via <see cref="WebApplicationFactory{T}"/>)
/// against the shared containers, signed in by request header instead of JWT Bearer, so authorization (401/403/404)
/// runs without an Identity provider.
/// </summary>
public abstract class GameWebAppTestBase
{
    protected WebApplicationFactory<Program> Factory { get; private set; } = null!;

    [OneTimeSetUp]
    public void BaseOneTimeSetUp()
    {
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UsePlatformTestHost(SharedTestInfrastructure.ConnectionString, SharedTestInfrastructure.RedisConnectionString);

            builder.ConfigureTestServices(services =>
            {
                services.AddPlatformTestAuthentication();
                ConfigureTestServices(services);
            });
        });
    }

    /// <summary>Adds or replaces services of the real app for one fixture. Runs after the harness's own.</summary>
    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    [OneTimeTearDown]
    public async Task BaseOneTimeTearDown()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }
    }

    /// <summary>No identity → endpoints requiring auth answer 401.</summary>
    protected HttpClient Anonymous() => Factory.CreateClient();

    /// <summary>Authenticated player (no admin scope).</summary>
    protected HttpClient AsPlayer(Guid playerId) => Factory.CreateClient().SignedInAs(playerId);

    /// <summary>Authenticated admin (carries the platform.admin scope).</summary>
    protected HttpClient AsAdmin(Guid adminId) => Factory.CreateClient().SignedInAs(adminId, "openid platform.admin");

    /// <summary>Seeds a 2-player in-progress stub session (as the InviteAccepted consumer would).</summary>
    protected Task<GameSession> SeedSessionAsync(Guid inviterId, Guid inviteeId)
        => SeedSessionAsync(StubGameProcessor.GameTypeKey, EmptyJson.Object, inviterId, inviteeId);

    /// <summary>
    /// Seeds a 2-player session of the given game with the app's own (DI-registered, policy-configured)
    /// processor, at the app's clock; games with a setup phase are left in Setup.
    /// </summary>
    protected async Task<GameSession> SeedSessionAsync(string gameType, JsonElement proposal, Guid inviterId, Guid inviteeId)
    {
        using var scope = Factory.Services.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IGameSessionRepository>();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        var processor = scope.ServiceProvider.GetRequiredService<IGameProcessorRegistry>().Get(gameType);
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

        var session = GameSession.CreateFromInvite(processor, Guid.CreateVersion7(), proposal, inviterId, inviteeId, now);
        await repo.AddAsync(session, CancellationToken.None);
        await db.SaveChangesAsync();
        return session;
    }
}
