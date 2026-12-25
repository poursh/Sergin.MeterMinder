using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddDevicePassword : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<byte[]>(
            name: "password",
            schema: "cn",
            table: "device_profile",
            type: "bytea",
            nullable: true);

        migrationBuilder.AddColumn<byte[]>(
            name: "password",
            schema: "cn",
            table: "device_model_profile",
            type: "bytea",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "password",
            schema: "cn",
            table: "device_profile");

        migrationBuilder.DropColumn(
            name: "password",
            schema: "cn",
            table: "device_model_profile");
    }
}
