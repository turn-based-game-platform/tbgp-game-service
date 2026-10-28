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

LoggingExtensions.ConfigurePlatformBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.UsePlatformSerilog();

    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddPlatformOpenApi();

    // The one platform JSON policy for every channel here — HTTP, the bus, the Redis cache and the game
    // processors (which require it). A central override, if ever needed, goes here and nowhere else.
    builder.Services.AddPlatformJson();

    builder.Services.AddGameInfrastructure(builder.Configuration);
    builder.Services.AddGameMessaging(builder.Configuration);

    // Shared Redis for read-through game-session caching (IPlatformCache) + eviction collector.
    builder.Services.AddPlatformRedis(builder.Configuration);

    builder.Services.AddPlatformSecurity(
        builder.Configuration["Auth:Authority"] ?? "http://localhost:5100",
        builder.Configuration["Auth:Audience"] ?? "turn-based-game-platform",
        builder.Configuration.GetValue<bool>("Auth:RequireHttpsMetadata"));

    builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(MakeTurnCommand).Assembly));
    builder.Services.AddValidatorsFromAssembly(typeof(MakeTurnCommand).Assembly);
    // The platform pipeline: Logging → Validation (the validators above) → CacheInvalidation → SaveChanges.
    builder.Services.AddPlatformBehaviors(withCacheInvalidation: true);

    builder.Services.AddPlatformWeb();

    var app = builder.Build();

    app.UsePlatformRequestLogging();

    // The error middleware first, so a failure anywhere below (authentication, an endpoint) and every
    // bodyless error status answer with the platform problem body.
    app.UsePlatformWeb();

    if (app.Environment.IsDevelopment())
    {
        app.UsePlatformSwagger();
    }

    app.UseAuthentication();
    app.UseAuthorization();
    app.MapGameEndpoints();
    app.MapPlatformVersion("game-service");

    // Apply EF Core migrations with a PostgreSQL advisory lock (blueprint §8.5).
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

/// <summary>
/// Exposed for integration tests (WebApplicationFactory).
/// </summary>
public partial class Program { }
