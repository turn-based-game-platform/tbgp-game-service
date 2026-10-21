using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TurnBasedGame.GameService.Infrastructure.Data;

namespace TurnBasedGame.GameService.Infrastructure;

/// <summary>
/// Design-time factory for <see cref="GameDbContext"/>, used by `dotnet ef` to
/// generate migrations without running the application.
/// </summary>
public sealed class GameDbContextFactory : IDesignTimeDbContextFactory<GameDbContext>
{
    public GameDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<GameDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=game_service;Username=game_service_user;Password=dev")
            .Options;

        return new GameDbContext(options);
    }
}
