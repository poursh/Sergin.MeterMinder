using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceManagement.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddDeviceFirmwareReport : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "device_firmware_report",
            schema: "dm",
            columns: table => new
            {
                device_id = table.Column<Guid>(type: "uuid", nullable: false),
                firmware = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                read_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                source_occurred_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_device_firmware_report", x => x.device_id);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "device_firmware_report",
            schema: "dm");
    }
}
