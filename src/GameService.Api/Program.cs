using FluentValidation;
using Platform.Shared.Caching;
using Platform.Shared.Infrastructure;
using Platform.Shared.Infrastructure.Persistence;
using Platform.Shared.Security;
using Platform.Shared.Web;
using Serilog;
using TurnBasedGame.GameService.Api.Endpoints;
using TurnBasedGame.GameService.Application.Commands.MakeTurn;
using TurnBasedGame.GameService.Infrastructure;
using TurnBasedGame.GameService.Infrastructure.Data;

// A container's health check runs this program with --healthcheck: it asks the running process's /ready and exits
// before anything below starts.
if (await ReadinessProbe.RunIfAskedAsync(args) is { } exitCode)
{
    return exitCode;
}

LoggingExtensions.ConfigurePlatformBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // First: the deployment's environment (addresses, connection strings, secrets) is the last configuration layer,
    // and every registration below reads its settings when it is added.
    builder.UsePlatformEnvironmentFile();

    builder.UsePlatformSerilog();

    builder.Services.AddOpenApi(options => options.UsePlatformDocument(
        "Game service",
        "Game sessions on pluggable games: a player's own games in their view, their setup and turns; an admin's registry " +
        "of every session, its history and the interventions — ending a game with a verdict, rolling it back.",
        new Dictionary<string, string>
        {
            [GameEndpoints.Tag] = "A game's sessions: a player's own, each in that player's view, its setup and turns; every " +
                "session for an admin, with its history and the admin's interventions."
        }));

    // The one platform JSON policy for every channel here — HTTP, the bus, the Redis cache and the game
    // processors (which require it). A central override, if ever needed, goes here and nowhere else.
    builder.Services.AddPlatformJson();

    builder.Services.AddGameInfrastructure(builder.Configuration);
    builder.Services.AddGameMessaging(builder.Configuration);

    // Redis only as a cache for read-through game-session caching (IPlatformCache) + eviction collector: best effort.
    builder.Services.AddPlatformRedisCache(builder.Configuration);

    builder.Services.AddPlatformSecurity(builder.Configuration);

    builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(MakeTurnCommand).Assembly));
    builder.Services.AddValidatorsFromAssembly(typeof(MakeTurnCommand).Assembly);
    // The platform pipeline: Logging → Validation (the validators above) → CacheInvalidation → SaveChanges.
    builder.Services.AddPlatformBehaviors();

    builder.Services.AddPlatformWeb();

    var app = builder.Build();

    app.UsePlatformRequestLogging();

    // The error middleware first, so a failure anywhere below (authentication, an endpoint) and every
    // bodyless error status answer with the platform problem body.
    app.UsePlatformWeb();

    // The API document and the page that reads it, where the deployment publishes them (Diagnostics:ApiDocument).
    app.MapPlatformOpenApi();

    app.UseAuthentication();
    app.UseAuthorization();
    app.MapGameEndpoints();
    app.MapPlatformVersion("game-service");

    // Apply EF Core migrations under a PostgreSQL advisory lock, so instances starting together never migrate at once.
    app.ApplyMigrations<GameDbContext>();

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");

    // Rethrow so the process exits with a failure code: swallowed, a crash at startup would look like a
    // clean exit, and the orchestrator would not restart the service.
    throw;
}
finally
{
    Log.CloseAndFlush();
}

return 0;

/// <summary>
/// Exposed for integration tests (WebApplicationFactory).
/// </summary>
public partial class Program { }
