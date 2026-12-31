using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddDeviceGateways : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "gateway_device_id",
            schema: "dc",
            table: "device_profile",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<byte>(
            name: "gateway_network_id",
            schema: "dc",
            table: "device_profile",
            type: "smallint",
            nullable: true);

        migrationBuilder.AddColumn<byte[]>(
            name: "gateway_physical_address",
            schema: "dc",
            table: "device_profile",
            type: "bytea",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "gateway_source_at_utc",
            schema: "dc",
            table: "device_profile",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "kind",
            schema: "dc",
            table: "device_model",
            type: "text",
            nullable: false,
            defaultValue: "meter");

        migrationBuilder.CreateIndex(
            name: "ix_device_profile_gateway_address",
            schema: "dc",
            table: "device_profile",
            columns: ["gateway_device_id", "gateway_network_id", "gateway_physical_address"],
            unique: true,
            filter: "deleted_at_utc IS NULL AND gateway_physical_address IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_device_profile_gateway_address",
            schema: "dc",
            table: "device_profile");

        migrationBuilder.DropColumn(
            name: "gateway_device_id",
            schema: "dc",
            table: "device_profile");

        migrationBuilder.DropColumn(
            name: "gateway_network_id",
            schema: "dc",
            table: "device_profile");

        migrationBuilder.DropColumn(
            name: "gateway_physical_address",
            schema: "dc",
            table: "device_profile");

        migrationBuilder.DropColumn(
            name: "gateway_source_at_utc",
            schema: "dc",
            table: "device_profile");

        migrationBuilder.DropColumn(
            name: "kind",
            schema: "dc",
            table: "device_model");
    }
}
