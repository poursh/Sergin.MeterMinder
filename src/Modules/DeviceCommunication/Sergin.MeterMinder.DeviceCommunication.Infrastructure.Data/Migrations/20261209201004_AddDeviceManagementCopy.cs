using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddDeviceManagementCopy : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "device",
            schema: "dc",
            columns: table => new
            {
                device_id = table.Column<Guid>(type: "uuid", nullable: false),
                device_id_text = table.Column<string>(type: "text", nullable: false),
                device_model_id = table.Column<Guid>(type: "uuid", nullable: false),
                source_occurred_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_device", x => x.device_id);
            });

        migrationBuilder.CreateTable(
            name: "device_model",
            schema: "dc",
            columns: table => new
            {
                device_model_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                manufacturer_id = table.Column<Guid>(type: "uuid", nullable: false),
                removed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                source_occurred_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_device_model", x => x.device_model_id);
            });

        migrationBuilder.CreateTable(
            name: "manufacturer",
            schema: "dc",
            columns: table => new
            {
                manufacturer_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                source_occurred_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_manufacturer", x => x.manufacturer_id);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "device",
            schema: "dc");

        migrationBuilder.DropTable(
            name: "device_model",
            schema: "dc");

        migrationBuilder.DropTable(
            name: "manufacturer",
            schema: "dc");
    }
}
