using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <summary>
/// A meter profile's highest push counter becomes nullable: NULL until a push is accepted, so a new meter's first push
/// (counter 0) is accepted. An existing 0 becomes NULL, which is exact: no push with counter 0 could have been accepted.
/// </summary>
public partial class NullableHighestPushCounter : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<long>(
            name: "highest_push_counter",
            schema: "dc",
            table: "meter_profile",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.Sql("UPDATE dc.meter_profile SET highest_push_counter = NULL WHERE highest_push_counter = 0;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("UPDATE dc.meter_profile SET highest_push_counter = 0 WHERE highest_push_counter IS NULL;");

        migrationBuilder.AlterColumn<long>(
            name: "highest_push_counter",
            schema: "dc",
            table: "meter_profile",
            type: "bigint",
            nullable: false,
            defaultValue: 0L,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);
    }
}
