using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddCosemRequests : Migration
{
    private static readonly string[] DeviceProfileIdRequestedAtColumns = ["device_profile_id", "requested_at_utc"];
    private static readonly bool[] RequestedAtDescending = [false, true];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "cosem_request",
            schema: "dc",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                device_profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                dm_device_id = table.Column<Guid>(type: "uuid", nullable: false),
                logical_device_name = table.Column<string>(type: "text", nullable: false),
                task_run_id = table.Column<Guid>(type: "uuid", nullable: false),
                task_run_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                operation = table.Column<string>(type: "text", nullable: false),
                class_id = table.Column<int>(type: "integer", nullable: false),
                obis = table.Column<string>(type: "text", nullable: false),
                index = table.Column<int>(type: "integer", nullable: false),
                catalog_entry = table.Column<string>(type: "text", nullable: true),
                value_xml = table.Column<string>(type: "text", nullable: true),
                status = table.Column<string>(type: "text", nullable: false),
                result_code = table.Column<string>(type: "text", nullable: true),
                result_xml = table.Column<string>(type: "text", nullable: true),
                error = table.Column<string>(type: "text", nullable: true),
                requested_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                requested_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                claimed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                claimed_by = table.Column<string>(type: "text", nullable: true),
                completed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_cosem_request", x => x.id);
            });

        migrationBuilder.CreateIndex(
            name: "ix_cosem_request_device_profile_id_requested_at_utc",
            schema: "dc",
            table: "cosem_request",
            columns: DeviceProfileIdRequestedAtColumns,
            descending: RequestedAtDescending);

        migrationBuilder.CreateIndex(
            name: "ix_cosem_request_one_unfinished",
            schema: "dc",
            table: "cosem_request",
            column: "device_profile_id",
            unique: true,
            filter: "status IN ('pending','claimed')");

        migrationBuilder.CreateIndex(
            name: "ix_cosem_request_pending",
            schema: "dc",
            table: "cosem_request",
            column: "requested_at_utc",
            filter: "status = 'pending'");

        migrationBuilder.CreateIndex(
            name: "ix_cosem_request_task_run_item_id",
            schema: "dc",
            table: "cosem_request",
            column: "task_run_item_id",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "cosem_request",
            schema: "dc");
    }
}
