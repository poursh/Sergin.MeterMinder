using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddTasks : Migration
{
    private static readonly string[] RunItemExclusiveKeyTargetIdColumns = ["exclusive_key", "target_id"];
    private static readonly string[] RunItemTargetIdRunIdColumns = ["target_id", "run_id"];
    private static readonly string[] RunItemStatusLastActivityColumns = ["status", "last_activity_at_utc"];
    private static readonly string[] RunActingUserIdStartedAtColumns = ["acting_user_id", "started_at_utc"];
    private static readonly string[] RunCommandNameScopeIdColumns = ["command_name", "scope_id"];
    private static readonly string[] RunScheduleIdStartedAtColumns = ["schedule_id", "started_at_utc"];
    private static readonly bool[] StartedAtDescending = [false, true];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:PostgresExtension:ltree", ",,");

        migrationBuilder.CreateTable(
            name: "task_schedules",
            schema: "dc",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                command_name = table.Column<string>(type: "text", nullable: false),
                arguments = table.Column<string>(type: "jsonb", nullable: false),
                cron = table.Column<string>(type: "text", nullable: false),
                time_zone_id = table.Column<string>(type: "text", nullable: false),
                state = table.Column<string>(type: "text", nullable: false),
                delegating_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                engine_trigger_id = table.Column<Guid>(type: "uuid", nullable: true),
                created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: false),
                deleted_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                deleted_by = table.Column<Guid>(type: "uuid", nullable: true),
                modified_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                modified_by = table.Column<Guid>(type: "uuid", nullable: true),
                row_version = table.Column<Guid>(type: "uuid", nullable: false),
                scope_id = table.Column<Guid>(type: "uuid", nullable: false),
                scope_path = table.Column<string>(type: "ltree", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_schedules", x => x.id);
                table.CheckConstraint("ck_task_schedules_soft_delete", "(deleted_at_utc IS NULL) = (deleted_by IS NULL)");
            });

        migrationBuilder.CreateTable(
            name: "task_runs",
            schema: "dc",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                schedule_id = table.Column<Guid>(type: "uuid", nullable: true),
                trigger = table.Column<string>(type: "text", nullable: false),
                acting_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                scope_id = table.Column<Guid>(type: "uuid", nullable: false),
                scope_path = table.Column<string>(type: "ltree", nullable: false),
                command_name = table.Column<string>(type: "text", nullable: false),
                arguments = table.Column<string>(type: "jsonb", nullable: false),
                target_kind = table.Column<string>(type: "text", nullable: false),
                status = table.Column<string>(type: "text", nullable: false),
                started_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                completed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                total = table.Column<int>(type: "integer", nullable: false),
                succeeded = table.Column<int>(type: "integer", nullable: false),
                failed = table.Column<int>(type: "integer", nullable: false),
                cancelled = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                skipped = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                cancel_requested_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_runs", x => x.id);
                table.ForeignKey(
                    name: "fk_task_runs_task_schedules_schedule_id",
                    column: x => x.schedule_id,
                    principalSchema: "dc",
                    principalTable: "task_schedules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "task_schedule_targets",
            schema: "dc",
            columns: table => new
            {
                target_id = table.Column<Guid>(type: "uuid", nullable: false),
                schedule_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: false),
                modified_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                modified_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_schedule_targets", x => new { x.schedule_id, x.target_id });
                table.ForeignKey(
                    name: "fk_task_schedule_targets_task_schedules_schedule_id",
                    column: x => x.schedule_id,
                    principalSchema: "dc",
                    principalTable: "task_schedules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "task_run_items",
            schema: "dc",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                run_id = table.Column<Guid>(type: "uuid", nullable: false),
                target_id = table.Column<Guid>(type: "uuid", nullable: true),
                target_label = table.Column<string>(type: "text", nullable: true),
                exclusive_key = table.Column<string>(type: "text", nullable: true),
                status = table.Column<string>(type: "text", nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                error_code = table.Column<string>(type: "text", nullable: true),
                error_description = table.Column<string>(type: "text", nullable: true),
                started_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                completed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                engine_job_id = table.Column<Guid>(type: "uuid", nullable: true),
                last_activity_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                progress = table.Column<short>(type: "smallint", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_task_run_items", x => x.id);
                table.ForeignKey(
                    name: "fk_task_run_items_task_runs_run_id",
                    column: x => x.run_id,
                    principalSchema: "dc",
                    principalTable: "task_runs",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_task_run_items_exclusive_unfinished",
            schema: "dc",
            table: "task_run_items",
            columns: RunItemExclusiveKeyTargetIdColumns,
            unique: true,
            filter: "exclusive_key IS NOT NULL AND status IN ('Pending', 'Running', 'Retrying')");

        migrationBuilder.CreateIndex(
            name: "ix_task_run_items_run_id",
            schema: "dc",
            table: "task_run_items",
            column: "run_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_run_items_target_id_run_id",
            schema: "dc",
            table: "task_run_items",
            columns: RunItemTargetIdRunIdColumns);

        migrationBuilder.CreateIndex(
            name: "ix_task_run_items_unfinished_last_activity",
            schema: "dc",
            table: "task_run_items",
            columns: RunItemStatusLastActivityColumns,
            filter: "status IN ('Pending', 'Running', 'Retrying')");

        migrationBuilder.CreateIndex(
            name: "ix_task_runs_acting_user_id_started_at_utc",
            schema: "dc",
            table: "task_runs",
            columns: RunActingUserIdStartedAtColumns,
            descending: StartedAtDescending);

        migrationBuilder.CreateIndex(
            name: "ix_task_runs_collection_running",
            schema: "dc",
            table: "task_runs",
            columns: RunCommandNameScopeIdColumns,
            unique: true,
            filter: "status = 'Running' AND target_kind = 'Collection'");

        migrationBuilder.CreateIndex(
            name: "ix_task_runs_schedule_id_running",
            schema: "dc",
            table: "task_runs",
            column: "schedule_id",
            unique: true,
            filter: "status = 'Running'");

        migrationBuilder.CreateIndex(
            name: "ix_task_runs_schedule_id_started_at_utc",
            schema: "dc",
            table: "task_runs",
            columns: RunScheduleIdStartedAtColumns,
            descending: StartedAtDescending);

        migrationBuilder.CreateIndex(
            name: "ix_task_schedule_targets_target_id",
            schema: "dc",
            table: "task_schedule_targets",
            column: "target_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_schedules_scope_id",
            schema: "dc",
            table: "task_schedules",
            column: "scope_id");

        migrationBuilder.CreateIndex(
            name: "ix_task_schedules_scope_path",
            schema: "dc",
            table: "task_schedules",
            column: "scope_path")
            .Annotation("Npgsql:IndexMethod", "gist");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "task_run_items",
            schema: "dc");

        migrationBuilder.DropTable(
            name: "task_schedule_targets",
            schema: "dc");

        migrationBuilder.DropTable(
            name: "task_runs",
            schema: "dc");

        migrationBuilder.DropTable(
            name: "task_schedules",
            schema: "dc");

        // ltree stays: the dm and ua scope columns use it, and Up only ensured it exists.
    }
}
