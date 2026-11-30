using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceManagement.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddExclusiveRunItems : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "skipped",
            schema: "dm",
            table: "task_runs",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "exclusive_key",
            schema: "dm",
            table: "task_run_items",
            type: "text",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_task_run_items_exclusive_unfinished",
            schema: "dm",
            table: "task_run_items",
            columns: ["exclusive_key", "target_id"],
            unique: true,
            filter: "exclusive_key IS NOT NULL AND status IN ('Pending', 'Running', 'Retrying')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_task_run_items_exclusive_unfinished",
            schema: "dm",
            table: "task_run_items");

        migrationBuilder.DropColumn(
            name: "skipped",
            schema: "dm",
            table: "task_runs");

        migrationBuilder.DropColumn(
            name: "exclusive_key",
            schema: "dm",
            table: "task_run_items");
    }
}
