using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceManagement.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddDeviceExpectedFirmware : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "expected_firmware_id",
            schema: "dm",
            table: "device",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_device_expected_firmware_id",
            schema: "dm",
            table: "device",
            column: "expected_firmware_id");

        migrationBuilder.AddForeignKey(
            name: "fk_device_firmware_version_expected_firmware_id",
            schema: "dm",
            table: "device",
            column: "expected_firmware_id",
            principalSchema: "dm",
            principalTable: "firmware_version",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_device_firmware_version_expected_firmware_id",
            schema: "dm",
            table: "device");

        migrationBuilder.DropIndex(
            name: "ix_device_expected_firmware_id",
            schema: "dm",
            table: "device");

        migrationBuilder.DropColumn(
            name: "expected_firmware_id",
            schema: "dm",
            table: "device");
    }
}
