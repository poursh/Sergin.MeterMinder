using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.Migrations;

/// <summary>
/// Renames the meter profile aggregate to device profile: the table and every key, index and constraint named after it, and
/// the wire name of the read event on outbox rows not delivered yet (<c>cn.meter.read.v1</c> to <c>cn.device.read.v1</c>), so
/// the relay does not find an unknown type. Data is kept; nothing is dropped. The keys stay readable: the Data Protection
/// purpose they were protected under, <c>Sergin.Connector.MeterKeys</c>, does not change.
/// </summary>
public partial class RenameMeterProfileToDeviceProfile : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(
            """
            ALTER TABLE cn.meter_profile RENAME TO device_profile;
            ALTER TABLE cn.device_profile RENAME CONSTRAINT pk_meter_profile TO pk_device_profile;
            ALTER TABLE cn.device_profile RENAME CONSTRAINT ck_meter_profile_soft_delete TO ck_device_profile_soft_delete;
            ALTER TABLE cn.device_profile
                RENAME CONSTRAINT fk_meter_profile_connection_profile_connection_profile_id
                TO fk_device_profile_connection_profile_connection_profile_id;
            ALTER INDEX cn.ix_meter_profile_connection_profile_id RENAME TO ix_device_profile_connection_profile_id;
            ALTER INDEX cn.ix_meter_profile_device_id RENAME TO ix_device_profile_device_id;
            ALTER INDEX cn.ix_meter_profile_logical_device_name RENAME TO ix_device_profile_logical_device_name;
            ALTER INDEX cn.ix_meter_profile_system_title RENAME TO ix_device_profile_system_title;

            UPDATE cn.outbox_messages SET type = 'cn.device.read.v1' WHERE type = 'cn.meter.read.v1';
            """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(
            """
            UPDATE cn.outbox_messages SET type = 'cn.meter.read.v1' WHERE type = 'cn.device.read.v1';

            ALTER INDEX cn.ix_device_profile_system_title RENAME TO ix_meter_profile_system_title;
            ALTER INDEX cn.ix_device_profile_logical_device_name RENAME TO ix_meter_profile_logical_device_name;
            ALTER INDEX cn.ix_device_profile_device_id RENAME TO ix_meter_profile_device_id;
            ALTER INDEX cn.ix_device_profile_connection_profile_id RENAME TO ix_meter_profile_connection_profile_id;
            ALTER TABLE cn.device_profile
                RENAME CONSTRAINT fk_device_profile_connection_profile_connection_profile_id
                TO fk_meter_profile_connection_profile_connection_profile_id;
            ALTER TABLE cn.device_profile RENAME CONSTRAINT ck_device_profile_soft_delete TO ck_meter_profile_soft_delete;
            ALTER TABLE cn.device_profile RENAME CONSTRAINT pk_device_profile TO pk_meter_profile;
            ALTER TABLE cn.device_profile RENAME TO meter_profile;
            """);
}
