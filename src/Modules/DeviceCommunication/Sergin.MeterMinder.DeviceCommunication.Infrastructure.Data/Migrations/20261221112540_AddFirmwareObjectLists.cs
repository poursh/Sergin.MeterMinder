using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddFirmwareObjectLists : Migration
{
    // A read record for every profile whose rows predate the table, so those meters compare at once. The firmware they were
    // read under is not known.
    internal const string BackfillReadRecords =
        """
        INSERT INTO dc.device_object_list_read (device_profile_id, read_at_utc, object_count, firmware)
        SELECT device_profile_id, max(read_at_utc), count(*)::int, NULL FROM dc.cosem_object GROUP BY device_profile_id
        ON CONFLICT DO NOTHING;
        """;

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "device_object_list_read",
            schema: "dc",
            columns: table => new
            {
                device_profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                read_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                object_count = table.Column<int>(type: "integer", nullable: true),
                firmware = table.Column<string>(type: "text", nullable: true),
                failed_firmware = table.Column<string>(type: "text", nullable: true),
                failed_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_device_object_list_read", x => x.device_profile_id);
            });

        migrationBuilder.CreateTable(
            name: "firmware_object_list",
            schema: "dc",
            columns: table => new
            {
                firmware_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                source = table.Column<string>(type: "text", nullable: false),
                promoted_from_profile_id = table.Column<Guid>(type: "uuid", nullable: true),
                promoted_from_device_text = table.Column<string>(type: "text", nullable: true),
                promoted_read_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: false),
                modified_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                modified_by = table.Column<Guid>(type: "uuid", nullable: true),
                row_version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_firmware_object_list", x => x.firmware_version_id);
            });

        migrationBuilder.CreateTable(
            name: "firmware_cosem_object",
            schema: "dc",
            columns: table => new
            {
                class_id = table.Column<int>(type: "integer", nullable: false),
                obis = table.Column<string>(type: "text", nullable: false),
                firmware_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                version = table.Column<byte>(type: "smallint", nullable: false),
                created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: false),
                modified_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                modified_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_firmware_cosem_object", x => new { x.firmware_version_id, x.class_id, x.obis });
                table.ForeignKey(
                    name: "fk_firmware_cosem_object_firmware_object_list_firmware_version",
                    column: x => x.firmware_version_id,
                    principalSchema: "dc",
                    principalTable: "firmware_object_list",
                    principalColumn: "firmware_version_id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.Sql(BackfillReadRecords);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "device_object_list_read",
            schema: "dc");

        migrationBuilder.DropTable(
            name: "firmware_cosem_object",
            schema: "dc");

        migrationBuilder.DropTable(
            name: "firmware_object_list",
            schema: "dc");
    }
}
