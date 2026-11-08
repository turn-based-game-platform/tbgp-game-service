using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using Platform.Shared.Testing;
using TurnBasedGame.GameService.Domain.Entities;
using TurnBasedGame.GameService.Domain.Games;
using TurnBasedGame.GameService.Domain.Repositories;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Integration.Tests;

/// <summary>
/// HTTP harness: boots the real game Api (via <see cref="WebApplicationFactory{T}"/>)
/// against the shared Testcontainers PostgreSQL, and replaces JWT Bearer auth with a
/// lightweight test scheme so authorization (401/403/404) can be exercised without a
/// running Identity provider. The caller's identity is supplied through request headers:
/// <c>X-Test-Sub</c> (the player id) and <c>X-Test-Scope</c> (space-delimited scopes).
/// </summary>
public abstract class GameWebAppTestBase
{
    protected WebApplicationFactory<Program> Factory { get; private set; } = null!;

    [OneTimeSetUp]
    public void BaseOneTimeSetUp()
    {
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", SharedTestInfrastructure.ConnectionString);
            builder.UseSetting("ConnectionStrings:redis", SharedTestInfrastructure.RedisConnectionString);
            // No broker here, and never the local one (a running Aspire stack has RabbitMQ on localhost: the test host
            // would join the dev service's exchanges and deliver its own outbox there).
            builder.UseSetting("RabbitMQ:Host", TestBroker.UnreachableHost);

            // No broker runs here, so the bus's connection retries are expected noise.
            builder.ConfigureLogging(logging => logging.AddPlatformTestLogging("MassTransit"));

            builder.ConfigureTestServices(services =>
            {
                services.AddAuthentication(TestAuthHandler.SchemeName)
                    .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });

                // Make the test scheme the default for authenticate/challenge/forbid, so
                // RequireAuthorization and the platform.admin policy evaluate the test principal.
                services.PostConfigure<AuthenticationOptions>(options =>
                {
                    options.DefaultScheme = TestAuthHandler.SchemeName;
                    options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
                    options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
                    options.DefaultForbidScheme = TestAuthHandler.SchemeName;
                });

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
    protected HttpClient AsPlayer(Guid playerId)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Sub", playerId.ToString());
        return client;
    }

    /// <summary>Authenticated admin (carries the platform.admin scope).</summary>
    protected HttpClient AsAdmin(Guid adminId)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Sub", adminId.ToString());
        client.DefaultRequestHeaders.Add("X-Test-Scope", "openid platform.admin");
        return client;
    }

    /// <summary>Seeds a 2-player in-progress stub session (as the InviteAccepted consumer would).</summary>
    protected Task<GameSession> SeedSessionAsync(Guid inviterId, Guid inviteeId)
        => SeedSessionAsync(StubGameProcessor.GameTypeKey, EmptyJson.Object, inviterId, inviteeId);

    /// <summary>
    /// Seeds a 2-player session of the given game with the app's own (DI-registered, policy-configured)
    /// processor; games with a setup phase are left in Setup.
    /// </summary>
    protected async Task<GameSession> SeedSessionAsync(string gameType, JsonElement proposal, Guid inviterId, Guid inviteeId)
    {
        using var scope = Factory.Services.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IGameSessionRepository>();
        var db = scope.ServiceProvider.GetRequiredService<GameDbContext>();
        var processor = scope.ServiceProvider.GetRequiredService<IGameProcessorRegistry>().Get(gameType);

        var session = GameSession.CreateFromInvite(processor, Guid.CreateVersion7(), proposal, inviterId, inviteeId);
        await repo.AddAsync(session, CancellationToken.None);
        await db.SaveChangesAsync();
        return session;
    }
}

/// <summary>Test auth: builds a principal from X-Test-Sub / X-Test-Scope headers.</summary>
internal sealed class TestAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Test-Sub", out var sub) || string.IsNullOrWhiteSpace(sub))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var claims = new List<Claim> { new("sub", sub.ToString()) };
        if (Request.Headers.TryGetValue("X-Test-Scope", out var scope) && !string.IsNullOrWhiteSpace(scope))
        {
            claims.Add(new Claim("scope", scope.ToString()));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}
