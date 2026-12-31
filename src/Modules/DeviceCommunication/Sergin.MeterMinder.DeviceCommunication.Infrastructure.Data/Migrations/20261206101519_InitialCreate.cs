using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "dc");

        migrationBuilder.CreateTable(
            name: "connection_settings",
            schema: "dc",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                client_sap = table.Column<int>(type: "integer", nullable: false),
                client_system_title = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                security_policy = table.Column<short>(type: "smallint", nullable: false),
                response_timeout = table.Column<int>(type: "integer", nullable: false),
                max_pdu_size = table.Column<int>(type: "integer", nullable: false),
                is_default = table.Column<bool>(type: "boolean", nullable: false),
                created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: false),
                deleted_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                deleted_by = table.Column<Guid>(type: "uuid", nullable: true),
                modified_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                modified_by = table.Column<Guid>(type: "uuid", nullable: true),
                row_version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_connection_settings", x => x.id);
                table.CheckConstraint("ck_connection_settings_soft_delete", "(deleted_at_utc IS NULL) = (deleted_by IS NULL)");
            });

        migrationBuilder.CreateTable(
            name: "inbox_messages",
            schema: "dc",
            columns: table => new
            {
                message_id = table.Column<Guid>(type: "uuid", nullable: false),
                handler = table.Column<string>(type: "text", nullable: false),
                processed_on_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_inbox_messages", x => new { x.message_id, x.handler });
            });

        migrationBuilder.CreateTable(
            name: "outbox_messages",
            schema: "dc",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                type = table.Column<string>(type: "text", nullable: false),
                content = table.Column<string>(type: "jsonb", nullable: false),
                occurred_on_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                correlation_id = table.Column<string>(type: "text", nullable: false),
                causation_id = table.Column<Guid>(type: "uuid", nullable: true),
                attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                processed_on_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                error = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outbox_messages", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_connection_settings_name",
            schema: "dc",
            table: "connection_settings",
            column: "name",
            unique: true,
            filter: "deleted_at_utc IS NULL");

        // At most one live default. An exclusion constraint rather than a partial unique index, because only a constraint can
        // be deferred: moving the default between two records is two UPDATEs in one save, valid only once both have run.
        migrationBuilder.Sql(
            """
            ALTER TABLE dc.connection_settings
                ADD CONSTRAINT ex_connection_settings_one_default
                EXCLUDE USING btree (is_default WITH =) WHERE (is_default AND deleted_at_utc IS NULL)
                DEFERRABLE INITIALLY DEFERRED;
            """);

        migrationBuilder.CreateIndex(
            name: "ix_outbox_messages_unprocessed",
            schema: "dc",
            table: "outbox_messages",
            column: "id",
            filter: "processed_on_utc IS NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "connection_settings",
            schema: "dc");

        migrationBuilder.DropTable(
            name: "inbox_messages",
            schema: "dc");

        migrationBuilder.DropTable(
            name: "outbox_messages",
            schema: "dc");
    }
}
