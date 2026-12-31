using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <inheritdoc />
public partial class AddDeviceModelProfiles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<Guid>(
            name: "connection_profile_id",
            schema: "dc",
            table: "device_profile",
            type: "uuid",
            nullable: true,
            oldClrType: typeof(Guid),
            oldType: "uuid");

        migrationBuilder.AddColumn<Guid>(
            name: "device_model_id",
            schema: "dc",
            table: "device_profile",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "pending_reason",
            schema: "dc",
            table: "device_profile",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "status",
            schema: "dc",
            table: "device_profile",
            type: "text",
            nullable: false,
            defaultValue: "Pending");

        migrationBuilder.CreateTable(
            name: "device_model_profile",
            schema: "dc",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                device_model_id = table.Column<Guid>(type: "uuid", nullable: false),
                standard = table.Column<string>(type: "text", nullable: false),
                connection_profile_id = table.Column<Guid>(type: "uuid", nullable: true),
                encryption_key = table.Column<byte[]>(type: "bytea", nullable: true),
                authentication_key = table.Column<byte[]>(type: "bytea", nullable: true),
                master_key = table.Column<byte[]>(type: "bytea", nullable: true),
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
                table.PrimaryKey("pk_device_model_profile", x => x.id);
                table.CheckConstraint("ck_device_model_profile_soft_delete", "(deleted_at_utc IS NULL) = (deleted_by IS NULL)");
                table.ForeignKey(
                    name: "fk_device_model_profile_connection_profile_connection_profile_",
                    column: x => x.connection_profile_id,
                    principalSchema: "dc",
                    principalTable: "connection_profile",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_device_profile_device_model_id",
            schema: "dc",
            table: "device_profile",
            column: "device_model_id");

        migrationBuilder.CreateIndex(
            name: "ix_device_model_profile_connection_profile_id",
            schema: "dc",
            table: "device_model_profile",
            column: "connection_profile_id");

        migrationBuilder.CreateIndex(
            name: "ix_device_model_profile_device_model_id",
            schema: "dc",
            table: "device_model_profile",
            column: "device_model_id",
            unique: true,
            filter: "deleted_at_utc IS NULL");

        // 1. One generic model profile per model a live connection profile was the default for, on that connection profile.
        //    The old unique index held a model to one record, so no model appears twice.
        migrationBuilder.Sql(
            """
            INSERT INTO dc.device_model_profile
                (id, device_model_id, standard, connection_profile_id, created_at_utc, created_by, row_version)
            SELECT gen_random_uuid(), m.device_model_id, 'generic', m.connection_profile_id,
                   now(), '01920000-0000-7000-8000-00000000000f', gen_random_uuid()
            FROM dc.connection_profile_model m
            JOIN dc.connection_profile c ON c.id = m.connection_profile_id AND c.deleted_at_utc IS NULL;
            """);

        // 2. The model defaults now live on the model profiles.
        migrationBuilder.DropTable(
            name: "connection_profile_model",
            schema: "dc");

        // 3. A device profile's model, from the copy of Device Management's devices. A profile with no copy row keeps null,
        //    which means no model profile: Generic, no defaults.
        migrationBuilder.Sql(
            """
            UPDATE dc.device_profile p
            SET device_model_id = d.device_model_id
            FROM dc.device d
            WHERE d.device_id = p.device_id;
            """);

        // 4. The status once, by the rule that held until now: a name and all three own keys make a profile Ready.
        migrationBuilder.Sql(
            """
            UPDATE dc.device_profile
            SET status = CASE
                    WHEN logical_device_name IS NULL
                      OR encryption_key IS NULL OR authentication_key IS NULL OR master_key IS NULL THEN 'Pending'
                    ELSE 'Ready'
                END,
                pending_reason = CASE
                    WHEN logical_device_name IS NULL THEN 'NoName'
                    WHEN encryption_key IS NULL OR authentication_key IS NULL OR master_key IS NULL THEN 'KeyMissing'
                    ELSE NULL
                END;
            """);

        // The column took a default only to add it to existing rows; the model has none.
        migrationBuilder.Sql("ALTER TABLE dc.device_profile ALTER COLUMN status DROP DEFAULT;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_device_profile_device_model_id",
            schema: "dc",
            table: "device_profile");

        migrationBuilder.DropColumn(
            name: "device_model_id",
            schema: "dc",
            table: "device_profile");

        migrationBuilder.DropColumn(
            name: "pending_reason",
            schema: "dc",
            table: "device_profile");

        migrationBuilder.DropColumn(
            name: "status",
            schema: "dc",
            table: "device_profile");

        // A profile that named none takes the default record again; with no default record the next statement fails.
        migrationBuilder.Sql(
            """
            UPDATE dc.device_profile
            SET connection_profile_id = (SELECT id FROM dc.connection_profile WHERE is_default AND deleted_at_utc IS NULL)
            WHERE connection_profile_id IS NULL;
            """);

        migrationBuilder.AlterColumn<Guid>(
            name: "connection_profile_id",
            schema: "dc",
            table: "device_profile",
            type: "uuid",
            nullable: false,
            defaultValue: Guid.Empty,
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldNullable: true);

        migrationBuilder.CreateTable(
            name: "connection_profile_model",
            schema: "dc",
            columns: table => new
            {
                connection_profile_id = table.Column<Guid>(type: "uuid", nullable: false),
                device_model_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: false),
                modified_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                modified_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_connection_profile_model", x => new { x.connection_profile_id, x.device_model_id });
                table.ForeignKey(
                    name: "fk_connection_profile_model_connection_profile_connection_prof",
                    column: x => x.connection_profile_id,
                    principalSchema: "dc",
                    principalTable: "connection_profile",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_connection_profile_model_device_model_id",
            schema: "dc",
            table: "connection_profile_model",
            column: "device_model_id",
            unique: true);

        // Back to model defaults: a live model profile on a connection profile maps its model there again.
        migrationBuilder.Sql(
            """
            INSERT INTO dc.connection_profile_model (connection_profile_id, device_model_id, created_at_utc, created_by)
            SELECT p.connection_profile_id, p.device_model_id, now(), '01920000-0000-7000-8000-00000000000f'
            FROM dc.device_model_profile p
            WHERE p.connection_profile_id IS NOT NULL AND p.deleted_at_utc IS NULL;
            """);

        migrationBuilder.DropTable(
            name: "device_model_profile",
            schema: "dc");
    }
}
