using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TurnBasedGame.GameService.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "game_sessions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                origin_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                origin_id = table.Column<Guid>(type: "uuid", nullable: false),
                game_type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                current_turn_participant_id = table.Column<Guid>(type: "uuid", nullable: true),
                current_step_number = table.Column<int>(type: "integer", nullable: false),
                board_state = table.Column<string>(type: "jsonb", nullable: false),
                config_json = table.Column<string>(type: "jsonb", nullable: false),
                start_board_state = table.Column<string>(type: "jsonb", nullable: false),
                created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                finished_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                end_kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                end_reason = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                created_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                updated_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                updated_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_game_sessions", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "inbox_state",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                message_id = table.Column<Guid>(type: "uuid", nullable: false),
                consumer_id = table.Column<Guid>(type: "uuid", nullable: false),
                lock_id = table.Column<Guid>(type: "uuid", nullable: false),
                row_version = table.Column<byte[]>(type: "bytea", rowVersion: true, nullable: true),
                received = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                receive_count = table.Column<int>(type: "integer", nullable: false),
                expiration_time = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                consumed = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                delivered = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                last_sequence_number = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_inbox_state", x => x.id);
                table.UniqueConstraint("ak_inbox_state_message_id_consumer_id", x => new { x.message_id, x.consumer_id });
            });

        migrationBuilder.CreateTable(
            name: "outbox_state",
            columns: table => new
            {
                outbox_id = table.Column<Guid>(type: "uuid", nullable: false),
                lock_id = table.Column<Guid>(type: "uuid", nullable: false),
                row_version = table.Column<byte[]>(type: "bytea", rowVersion: true, nullable: true),
                created = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                delivered = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                last_sequence_number = table.Column<long>(type: "bigint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outbox_state", x => x.outbox_id);
            });

        migrationBuilder.CreateTable(
            name: "game_session_players",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                game_session_id = table.Column<Guid>(type: "uuid", nullable: false),
                player_id = table.Column<Guid>(type: "uuid", nullable: false),
                turn_order = table.Column<int>(type: "integer", nullable: false),
                standing = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                rank = table.Column<int>(type: "integer", nullable: true),
                score = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_game_session_players", x => x.id);
                table.ForeignKey(
                    name: "fk_game_session_players_game_sessions_game_session_id",
                    column: x => x.game_session_id,
                    principalTable: "game_sessions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "session_state_history",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                game_session_id = table.Column<Guid>(type: "uuid", nullable: false),
                step_number = table.Column<int>(type: "integer", nullable: false),
                from_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                to_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                transition_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                is_superseded = table.Column<bool>(type: "boolean", nullable: false),
                occurred_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                triggered_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_session_state_history", x => x.id);
                table.ForeignKey(
                    name: "fk_session_state_history_game_sessions_game_session_id",
                    column: x => x.game_session_id,
                    principalTable: "game_sessions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "turn_history",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                game_session_id = table.Column<Guid>(type: "uuid", nullable: false),
                step_number = table.Column<int>(type: "integer", nullable: false),
                acted_by_participant_id = table.Column<Guid>(type: "uuid", nullable: false),
                action_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                action_payload = table.Column<string>(type: "jsonb", nullable: true),
                board_state_after = table.Column<string>(type: "jsonb", nullable: false),
                next_turn_participant_id = table.Column<Guid>(type: "uuid", nullable: true),
                is_superseded = table.Column<bool>(type: "boolean", nullable: false),
                occurred_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_turn_history", x => x.id);
                table.ForeignKey(
                    name: "fk_turn_history_game_sessions_game_session_id",
                    column: x => x.game_session_id,
                    principalTable: "game_sessions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "outbox_message",
            columns: table => new
            {
                sequence_number = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                enqueue_time = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                sent_time = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                headers = table.Column<string>(type: "text", nullable: true),
                properties = table.Column<string>(type: "text", nullable: true),
                inbox_message_id = table.Column<Guid>(type: "uuid", nullable: true),
                inbox_consumer_id = table.Column<Guid>(type: "uuid", nullable: true),
                outbox_id = table.Column<Guid>(type: "uuid", nullable: true),
                message_id = table.Column<Guid>(type: "uuid", nullable: false),
                content_type = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                message_type = table.Column<string>(type: "text", nullable: false),
                body = table.Column<string>(type: "text", nullable: false),
                conversation_id = table.Column<Guid>(type: "uuid", nullable: true),
                correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                initiator_id = table.Column<Guid>(type: "uuid", nullable: true),
                request_id = table.Column<Guid>(type: "uuid", nullable: true),
                source_address = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                destination_address = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                response_address = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                fault_address = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                expiration_time = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outbox_message", x => x.sequence_number);
                table.ForeignKey(
                    name: "fk_outbox_message_inbox_state_inbox_message_id_inbox_consumer_",
                    columns: x => new { x.inbox_message_id, x.inbox_consumer_id },
                    principalTable: "inbox_state",
                    principalColumns: new[] { "message_id", "consumer_id" });
                table.ForeignKey(
                    name: "fk_outbox_message_outbox_state_outbox_id",
                    column: x => x.outbox_id,
                    principalTable: "outbox_state",
                    principalColumn: "outbox_id");
            });

        migrationBuilder.CreateIndex(
            name: "ix_game_session_players_game_session_id",
            table: "game_session_players",
            column: "game_session_id");

        migrationBuilder.CreateIndex(
            name: "ix_game_session_players_player_sessions",
            table: "game_session_players",
            columns: new[] { "player_id", "game_session_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_game_sessions_finished",
            table: "game_sessions",
            columns: new[] { "finished_at_utc", "id" });

        migrationBuilder.CreateIndex(
            name: "ix_game_sessions_game_type",
            table: "game_sessions",
            columns: new[] { "game_type", "id" });

        migrationBuilder.CreateIndex(
            name: "ix_game_sessions_origin_type_origin_id",
            table: "game_sessions",
            columns: new[] { "origin_type", "origin_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_game_sessions_status",
            table: "game_sessions",
            columns: new[] { "status", "id" });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_state_delivered",
            table: "inbox_state",
            column: "delivered");

        migrationBuilder.CreateIndex(
            name: "ix_outbox_message_enqueue_time",
            table: "outbox_message",
            column: "enqueue_time");

        migrationBuilder.CreateIndex(
            name: "ix_outbox_message_expiration_time",
            table: "outbox_message",
            column: "expiration_time");

        migrationBuilder.CreateIndex(
            name: "ix_outbox_message_inbox_message_id_inbox_consumer_id_sequence_",
            table: "outbox_message",
            columns: new[] { "inbox_message_id", "inbox_consumer_id", "sequence_number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_outbox_message_outbox_id_sequence_number",
            table: "outbox_message",
            columns: new[] { "outbox_id", "sequence_number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_outbox_state_created",
            table: "outbox_state",
            column: "created");

        migrationBuilder.CreateIndex(
            name: "ix_session_state_history_game_session_id",
            table: "session_state_history",
            column: "game_session_id");

        migrationBuilder.CreateIndex(
            name: "ix_turn_history_feed",
            table: "turn_history",
            columns: new[] { "game_session_id", "step_number", "id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "game_session_players");

        migrationBuilder.DropTable(
            name: "outbox_message");

        migrationBuilder.DropTable(
            name: "session_state_history");

        migrationBuilder.DropTable(
            name: "turn_history");

        migrationBuilder.DropTable(
            name: "inbox_state");

        migrationBuilder.DropTable(
            name: "outbox_state");

        migrationBuilder.DropTable(
            name: "game_sessions");
    }
}
