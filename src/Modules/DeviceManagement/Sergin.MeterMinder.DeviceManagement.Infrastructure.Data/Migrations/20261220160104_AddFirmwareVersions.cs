using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceManagement.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddFirmwareVersions : Migration
{
    private static readonly string[] DeviceModelVersionColumns = ["device_model_id", "version"];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "firmware_version",
            schema: "dm",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                device_model_id = table.Column<Guid>(type: "uuid", nullable: false),
                version = table.Column<string>(type: "text", nullable: false),
                release_date = table.Column<DateOnly>(type: "date", nullable: true),
                note = table.Column<string>(type: "text", nullable: true),
                created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: false),
                deleted_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                deleted_by = table.Column<Guid>(type: "uuid", nullable: true),
                modified_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                modified_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_firmware_version", x => x.id);
                table.CheckConstraint("ck_firmware_version_soft_delete", "(deleted_at_utc IS NULL) = (deleted_by IS NULL)");
                table.ForeignKey(
                    name: "fk_firmware_version_device_model_device_model_id",
                    column: x => x.device_model_id,
                    principalSchema: "dm",
                    principalTable: "device_model",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_firmware_version_device_model_id_version",
            schema: "dm",
            table: "firmware_version",
            columns: DeviceModelVersionColumns,
            unique: true,
            filter: "deleted_at_utc IS NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "firmware_version",
            schema: "dm");
    }
}
