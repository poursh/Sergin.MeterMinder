using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceManagement.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddDeviceGateway : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "gateway_id",
            schema: "dm",
            table: "device",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_device_gateway_id",
            schema: "dm",
            table: "device",
            column: "gateway_id");

        migrationBuilder.AddForeignKey(
            name: "fk_device_device_gateway_id",
            schema: "dm",
            table: "device",
            column: "gateway_id",
            principalSchema: "dm",
            principalTable: "device",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_device_device_gateway_id",
            schema: "dm",
            table: "device");

        migrationBuilder.DropIndex(
            name: "ix_device_gateway_id",
            schema: "dm",
            table: "device");

        migrationBuilder.DropColumn(
            name: "gateway_id",
            schema: "dm",
            table: "device");
    }
}
