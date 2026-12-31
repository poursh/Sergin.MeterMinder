using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddFirmwareIndexes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "ix_firmware_version_device_model_id",
            schema: "dc",
            table: "firmware_version",
            column: "device_model_id");

        migrationBuilder.CreateIndex(
            name: "ix_device_profile_expected_firmware_id",
            schema: "dc",
            table: "device_profile",
            column: "expected_firmware_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_firmware_version_device_model_id",
            schema: "dc",
            table: "firmware_version");

        migrationBuilder.DropIndex(
            name: "ix_device_profile_expected_firmware_id",
            schema: "dc",
            table: "device_profile");
    }
}
