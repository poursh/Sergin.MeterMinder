using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddModelDefaults : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "connection_settings_model",
            schema: "dc",
            columns: table => new
            {
                device_model_id = table.Column<Guid>(type: "uuid", nullable: false),
                connection_settings_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: false),
                modified_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                modified_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_connection_settings_model", x => new { x.connection_settings_id, x.device_model_id });
                table.ForeignKey(
                    name: "fk_connection_settings_model_connection_settings_connection_se",
                    column: x => x.connection_settings_id,
                    principalSchema: "dc",
                    principalTable: "connection_settings",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        // One live record per model: DeleteConnectionSettings clears a record's models before its soft delete, so a row here
        // always belongs to a live record, and the index over every row is the "among live settings" guarantee.
        migrationBuilder.CreateIndex(
            name: "ix_connection_settings_model_device_model_id",
            schema: "dc",
            table: "connection_settings_model",
            column: "device_model_id",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "connection_settings_model",
            schema: "dc");
    }
}
