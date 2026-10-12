using MassTransit;
using Microsoft.EntityFrameworkCore;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Infrastructure.Data;

public sealed class GameDbContext : DbContext
{
    public DbSet<GameSession> GameSessions => Set<GameSession>();
    public DbSet<SessionParticipant> SessionParticipants => Set<SessionParticipant>();
    public DbSet<TurnHistory> TurnHistory => Set<TurnHistory>();
    public DbSet<SessionStateHistory> SessionStateHistory => Set<SessionStateHistory>();

    public GameDbContext(DbContextOptions<GameDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(GameDbContext).Assembly);
        builder.AddTransactionalOutboxEntities();
    }
}