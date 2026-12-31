using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddFirmware : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "expected_firmware_id",
            schema: "dc",
            table: "device_profile",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "expected_firmware_source_at_utc",
            schema: "dc",
            table: "device_profile",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "device_model_profile_firmware_connection",
            schema: "dc",
            columns: table => new
            {
                firmware_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                device_model_profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                connection_profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: false),
                modified_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                modified_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_device_model_profile_firmware_connection", x => new { x.device_model_profile_id, x.firmware_version_id });
                table.ForeignKey(
                    name: "fk_device_model_profile_firmware_connection_connection_profile",
                    column: x => x.connection_profile_id,
                    principalSchema: "dc",
                    principalTable: "connection_profile",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_device_model_profile_firmware_connection_device_model_profi",
                    column: x => x.device_model_profile_id,
                    principalSchema: "dc",
                    principalTable: "device_model_profile",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "firmware_version",
            schema: "dc",
            columns: table => new
            {
                firmware_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                device_model_id = table.Column<Guid>(type: "uuid", nullable: false),
                version = table.Column<string>(type: "text", nullable: false),
                removed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                source_occurred_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_firmware_version", x => x.firmware_version_id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_device_model_profile_firmware_connection_connection_profile",
            schema: "dc",
            table: "device_model_profile_firmware_connection",
            column: "connection_profile_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "device_model_profile_firmware_connection",
            schema: "dc");

        migrationBuilder.DropTable(
            name: "firmware_version",
            schema: "dc");

        migrationBuilder.DropColumn(
            name: "expected_firmware_id",
            schema: "dc",
            table: "device_profile");

        migrationBuilder.DropColumn(
            name: "expected_firmware_source_at_utc",
            schema: "dc",
            table: "device_profile");
    }
}
