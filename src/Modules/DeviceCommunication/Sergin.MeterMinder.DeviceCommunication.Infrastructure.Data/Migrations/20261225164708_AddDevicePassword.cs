using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddDevicePassword : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte[]>(
            name: "password",
            schema: "dc",
            table: "device_profile",
            type: "bytea",
            nullable: true);

        migrationBuilder.AddColumn<byte[]>(
            name: "password",
            schema: "dc",
            table: "device_model_profile",
            type: "bytea",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_device_profile_gateway_device_id",
            schema: "dc",
            table: "device_profile",
            column: "gateway_device_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_device_profile_gateway_device_id",
            schema: "dc",
            table: "device_profile");

        migrationBuilder.DropColumn(
            name: "password",
            schema: "dc",
            table: "device_profile");

        migrationBuilder.DropColumn(
            name: "password",
            schema: "dc",
            table: "device_model_profile");
    }
}
