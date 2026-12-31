using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddCosemObjects : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "cosem_object",
            schema: "dc",
            columns: table => new
            {
                device_profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                class_id = table.Column<int>(type: "integer", nullable: false),
                obis = table.Column<string>(type: "text", nullable: false),
                version = table.Column<short>(type: "smallint", nullable: false),
                attribute_access = table.Column<string>(type: "jsonb", nullable: false),
                method_access = table.Column<string>(type: "jsonb", nullable: false),
                read_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_cosem_object", x => new { x.device_profile_id, x.obis, x.class_id });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "cosem_object",
            schema: "dc");
    }
}
