using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddDevicePresence : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "device_presence",
            schema: "dc",
            columns: table => new
            {
                device_profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                connector = table.Column<string>(type: "text", nullable: false),
                connected_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                last_seen_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_device_presence", x => x.device_profile_id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_device_presence_connector",
            schema: "dc",
            table: "device_presence",
            column: "connector");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "device_presence",
            schema: "dc");
    }
}
