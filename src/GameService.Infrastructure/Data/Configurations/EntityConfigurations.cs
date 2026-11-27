using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TurnBasedGame.GameService.Domain.Entities;

namespace TurnBasedGame.GameService.Infrastructure.Data.Configurations;

public sealed class GameSessionConfiguration : IEntityTypeConfiguration<GameSession>
{
    /// <summary>The admin registry filtered by status, by id (a UUIDv7 — the order the sessions were created).</summary>
    public const string StatusIndex = "ix_game_sessions_status";

    /// <summary>The admin registry filtered by game, by id.</summary>
    public const string GameTypeIndex = "ix_game_sessions_game_type";

    /// <summary>The admin registry ordered by when a game ended.</summary>
    public const string FinishedIndex = "ix_game_sessions_finished";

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
        builder.Property(x => x.UpdatedAtUtc).IsRequired();
        builder.HasIndex(x => new { x.Status, x.Id }, StatusIndex).HasDatabaseName(StatusIndex);
        builder.HasIndex(x => new { x.GameType, x.Id }, GameTypeIndex).HasDatabaseName(GameTypeIndex);
        builder.HasIndex(x => new { x.FinishedAtUtc, x.Id }, FinishedIndex).HasDatabaseName(FinishedIndex);

        // One session per origin (one per accepted invite): the business key behind an idempotent consumer.
        // The consumer checks it first; this index refuses the second insert when two deliveries race.
        builder.HasIndex(x => new { x.OriginType, x.OriginId }).IsUnique();
        builder.HasMany(x => x.Participants).WithOne().HasForeignKey(x => x.GameSessionId).OnDelete(DeleteBehavior.Cascade);
        builder.Ignore(x => x.TurnHistory);
        builder.Ignore(x => x.StateHistory);
    }
}

public sealed class GameSessionPlayerConfiguration : IEntityTypeConfiguration<GameSessionPlayer>
{
    /// <summary>A player's sessions, by session id (a UUIDv7 — the order they were created): the feed "my games".</summary>
    public const string PlayerSessionsIndex = "ix_game_session_players_player_sessions";

    public void Configure(EntityTypeBuilder<GameSessionPlayer> builder)
    {
        builder.ToTable("game_session_players");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.GameSessionId).IsRequired();
        builder.Property(x => x.PlayerId).IsRequired();
        builder.Property(x => x.TurnOrder).IsRequired();
        builder.Property(x => x.Standing).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Rank);
        builder.Property(x => x.Score).HasPrecision(18, 3);
        builder.HasIndex(x => x.GameSessionId);

        // A player has one seat in a session. The index also serves "my games": the player's seats, in session order.
        builder.HasIndex(x => new { x.PlayerId, x.GameSessionId }, PlayerSessionsIndex).HasDatabaseName(PlayerSessionsIndex).IsUnique();
    }
}

public sealed class TurnHistoryConfiguration : IEntityTypeConfiguration<TurnHistory>
{
    /// <summary>A session's turns by step (also the lookup of the whole journal).</summary>
    public const string FeedIndex = "ix_turn_history_feed";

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

        // The id closes the order: after a rollback a step number repeats (the superseded entry and the replayed one).
        builder.HasIndex(x => new { x.GameSessionId, x.StepNumber, x.Id }, FeedIndex).HasDatabaseName(FeedIndex);

        // The journal is mapped apart from its session (no navigation), yet held to it by the database: a turn of no
        // session is refused. Journals are only appended to and a session is never deleted, so nothing cascades.
        builder.HasOne<GameSession>().WithMany().HasForeignKey(x => x.GameSessionId).OnDelete(DeleteBehavior.Restrict);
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

        // Held to its session by the database, as the turns are: a transition of no session is refused.
        builder.HasOne<GameSession>().WithMany().HasForeignKey(x => x.GameSessionId).OnDelete(DeleteBehavior.Restrict);
    }
}
