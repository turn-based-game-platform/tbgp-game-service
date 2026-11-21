using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Platform.Shared.Infrastructure.Persistence;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Infrastructure;

/// <summary>
/// Design-time factory for <see cref="GameDbContext"/>, used by `dotnet ef` to
/// generate migrations without running the application — with the platform's Npgsql configuration (the snake_case
/// names), as at run time.
/// </summary>
public sealed class GameDbContextFactory : IDesignTimeDbContextFactory<GameDbContext>
{
    public GameDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<GameDbContext>()
            .UsePlatformNpgsql("Host=localhost;Port=5432;Database=game_service;Username=game_service_user;Password=dev")
            .Options;

        return new GameDbContext(options);
    }
}
