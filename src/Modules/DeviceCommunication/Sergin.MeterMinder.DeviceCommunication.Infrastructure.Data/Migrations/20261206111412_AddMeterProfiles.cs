using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddMeterProfiles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "data_protection_keys",
            schema: "dc",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                friendly_name = table.Column<string>(type: "text", nullable: true),
                xml = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_data_protection_keys", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "meter_profile",
            schema: "dc",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                device_id = table.Column<Guid>(type: "uuid", nullable: false),
                logical_device_name = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                system_title = table.Column<byte[]>(type: "bytea", nullable: true),
                connection_settings_id = table.Column<Guid>(type: "uuid", nullable: false),
                encryption_key = table.Column<byte[]>(type: "bytea", nullable: true),
                authentication_key = table.Column<byte[]>(type: "bytea", nullable: true),
                master_key = table.Column<byte[]>(type: "bytea", nullable: true),
                highest_push_counter = table.Column<long>(type: "bigint", nullable: false),
                last_read_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: false),
                deleted_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                deleted_by = table.Column<Guid>(type: "uuid", nullable: true),
                modified_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                modified_by = table.Column<Guid>(type: "uuid", nullable: true),
                row_version = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_meter_profile", x => x.id);
                table.CheckConstraint("ck_meter_profile_soft_delete", "(deleted_at_utc IS NULL) = (deleted_by IS NULL)");
                table.ForeignKey(
                    name: "fk_meter_profile_connection_settings_connection_settings_id",
                    column: x => x.connection_settings_id,
                    principalSchema: "dc",
                    principalTable: "connection_settings",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_meter_profile_connection_settings_id",
            schema: "dc",
            table: "meter_profile",
            column: "connection_settings_id");

        migrationBuilder.CreateIndex(
            name: "ix_meter_profile_device_id",
            schema: "dc",
            table: "meter_profile",
            column: "device_id",
            unique: true,
            filter: "deleted_at_utc IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_meter_profile_logical_device_name",
            schema: "dc",
            table: "meter_profile",
            column: "logical_device_name",
            unique: true,
            filter: "deleted_at_utc IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_meter_profile_system_title",
            schema: "dc",
            table: "meter_profile",
            column: "system_title",
            unique: true,
            filter: "deleted_at_utc IS NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "data_protection_keys",
            schema: "dc");

        migrationBuilder.DropTable(
            name: "meter_profile",
            schema: "dc");
    }
}
