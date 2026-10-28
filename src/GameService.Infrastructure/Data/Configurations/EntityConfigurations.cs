using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Infrastructure.Data.Configurations;

public sealed class GameSessionConfiguration : IEntityTypeConfiguration<GameSession>
{
    public void Configure(EntityTypeBuilder<GameSession> builder)
    {
        builder.ToTable("game_sessions");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.OriginType).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.OriginId).IsRequired();
        builder.Property(x => x.GameType).IsRequired().HasMaxLength(50);
        builder.Property(x => x.Status).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.CurrentTurnParticipantId);
        builder.Property(x => x.CurrentStepNumber).IsRequired();
        builder.Property(x => x.BoardState).IsRequired().HasColumnType("jsonb")
            .HasConversion(JsonElementConversion.Converter, JsonElementConversion.Comparer);
        builder.Property(x => x.ConfigJson).IsRequired().HasColumnType("jsonb")
            .HasConversion(JsonElementConversion.Converter, JsonElementConversion.Comparer);
        builder.Property(x => x.StartBoardState).IsRequired().HasColumnType("jsonb")
            .HasConversion(JsonElementConversion.Converter, JsonElementConversion.Comparer);
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.FinishedAtUtc);
        builder.Property(x => x.EndKind).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.EndReason).HasMaxLength(100);
        builder.Property(x => x.CreatedBy).HasMaxLength(100);
        builder.Property(x => x.UpdatedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedBy).HasMaxLength(100);
        builder.HasIndex(x => x.Status);

        // One session per origin (one per accepted invite): the business key behind an idempotent consumer.
        // The consumer checks it first; this index refuses the second insert when two deliveries race.
        builder.HasIndex(x => new { x.OriginType, x.OriginId }).IsUnique();
        builder.HasMany(x => x.Participants).WithOne().HasForeignKey("game_session_id").OnDelete(DeleteBehavior.Cascade);
        builder.Ignore(x => x.TurnHistory);
        builder.Ignore(x => x.StateHistory);
        builder.Property<uint>("xmin").IsRowVersion().IsConcurrencyToken();
    }
}

public sealed class GameSessionPlayerConfiguration : IEntityTypeConfiguration<GameSessionPlayer>
{
    public void Configure(EntityTypeBuilder<GameSessionPlayer> builder)
    {
        builder.ToTable("game_session_players");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.GameSessionId).IsRequired().HasColumnName("game_session_id");
        builder.Property(x => x.PlayerId).IsRequired();
        builder.Property(x => x.TurnOrder).IsRequired();
        builder.Property(x => x.Standing).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Rank);
        builder.Property(x => x.Score).HasPrecision(18, 3);
        builder.HasIndex(x => x.GameSessionId);
        builder.HasIndex(x => x.PlayerId);
    }
}

public sealed class TurnHistoryConfiguration : IEntityTypeConfiguration<TurnHistory>
{
    public void Configure(EntityTypeBuilder<TurnHistory> builder)
    {
        builder.ToTable("turn_history");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.GameSessionId).IsRequired();
        builder.Property(x => x.StepNumber).IsRequired();
        builder.Property(x => x.ActedByParticipantId).IsRequired();
        builder.Property(x => x.ActionType).IsRequired().HasMaxLength(20);
        builder.Property(x => x.ActionPayload).HasColumnType("jsonb")
            .HasConversion(JsonElementConversion.NullableConverter, JsonElementConversion.NullableComparer);
        builder.Property(x => x.BoardStateAfter).IsRequired().HasColumnType("jsonb")
            .HasConversion(JsonElementConversion.Converter, JsonElementConversion.Comparer);
        builder.Property(x => x.NextTurnParticipantId);
        builder.Property(x => x.IsSuperseded).IsRequired();
        builder.Property(x => x.OccurredAtUtc).IsRequired();
        builder.HasIndex(x => x.GameSessionId);
    }
}

public sealed class SessionStateHistoryConfiguration : IEntityTypeConfiguration<SessionStateHistory>
{
    public void Configure(EntityTypeBuilder<SessionStateHistory> builder)
    {
        builder.ToTable("session_state_history");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.GameSessionId).IsRequired();
        builder.Property(x => x.StepNumber).IsRequired();
        builder.Property(x => x.FromStatus).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.ToStatus).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.TransitionType).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.IsSuperseded).IsRequired();
        builder.Property(x => x.OccurredAtUtc).IsRequired();
        builder.Property(x => x.TriggeredBy);
        builder.HasIndex(x => x.GameSessionId);
    }
}
