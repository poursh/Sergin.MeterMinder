using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddReportedFirmware : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "reported_firmware",
            schema: "cn",
            table: "device_profile",
            type: "character varying(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "reported_firmware_at_utc",
            schema: "cn",
            table: "device_profile",
            type: "timestamp with time zone",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "reported_firmware",
            schema: "cn",
            table: "device_profile");

        migrationBuilder.DropColumn(
            name: "reported_firmware_at_utc",
            schema: "cn",
            table: "device_profile");
    }
}
