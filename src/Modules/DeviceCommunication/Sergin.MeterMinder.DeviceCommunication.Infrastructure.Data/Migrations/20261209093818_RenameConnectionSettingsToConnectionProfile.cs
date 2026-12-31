using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.Migrations;

/// <summary>
/// Renames the connection settings aggregate to connection profile: the two tables, the meter profile's reference column,
/// and every key, index and constraint named after them. Data is kept; nothing is dropped.
/// </summary>
public partial class RenameConnectionSettingsToConnectionProfile : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(
            """
            ALTER TABLE dc.connection_settings RENAME TO connection_profile;
            ALTER TABLE dc.connection_profile RENAME CONSTRAINT pk_connection_settings TO pk_connection_profile;
            ALTER TABLE dc.connection_profile RENAME CONSTRAINT ck_connection_settings_soft_delete TO ck_connection_profile_soft_delete;
            ALTER TABLE dc.connection_profile RENAME CONSTRAINT ex_connection_settings_one_default TO ex_connection_profile_one_default;
            ALTER INDEX dc.ix_connection_settings_name RENAME TO ix_connection_profile_name;

            ALTER TABLE dc.connection_settings_model RENAME TO connection_profile_model;
            ALTER TABLE dc.connection_profile_model RENAME COLUMN connection_settings_id TO connection_profile_id;
            ALTER TABLE dc.connection_profile_model RENAME CONSTRAINT pk_connection_settings_model TO pk_connection_profile_model;
            ALTER TABLE dc.connection_profile_model
                RENAME CONSTRAINT fk_connection_settings_model_connection_settings_connection_se
                TO fk_connection_profile_model_connection_profile_connection_prof;
            ALTER INDEX dc.ix_connection_settings_model_device_model_id RENAME TO ix_connection_profile_model_device_model_id;

            ALTER TABLE dc.meter_profile RENAME COLUMN connection_settings_id TO connection_profile_id;
            ALTER TABLE dc.meter_profile
                RENAME CONSTRAINT fk_meter_profile_connection_settings_connection_settings_id
                TO fk_meter_profile_connection_profile_connection_profile_id;
            ALTER INDEX dc.ix_meter_profile_connection_settings_id RENAME TO ix_meter_profile_connection_profile_id;
            """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(
            """
            ALTER INDEX dc.ix_meter_profile_connection_profile_id RENAME TO ix_meter_profile_connection_settings_id;
            ALTER TABLE dc.meter_profile
                RENAME CONSTRAINT fk_meter_profile_connection_profile_connection_profile_id
                TO fk_meter_profile_connection_settings_connection_settings_id;
            ALTER TABLE dc.meter_profile RENAME COLUMN connection_profile_id TO connection_settings_id;

            ALTER INDEX dc.ix_connection_profile_model_device_model_id RENAME TO ix_connection_settings_model_device_model_id;
            ALTER TABLE dc.connection_profile_model
                RENAME CONSTRAINT fk_connection_profile_model_connection_profile_connection_prof
                TO fk_connection_settings_model_connection_settings_connection_se;
            ALTER TABLE dc.connection_profile_model RENAME CONSTRAINT pk_connection_profile_model TO pk_connection_settings_model;
            ALTER TABLE dc.connection_profile_model RENAME COLUMN connection_profile_id TO connection_settings_id;
            ALTER TABLE dc.connection_profile_model RENAME TO connection_settings_model;

            ALTER INDEX dc.ix_connection_profile_name RENAME TO ix_connection_settings_name;
            ALTER TABLE dc.connection_profile RENAME CONSTRAINT ex_connection_profile_one_default TO ex_connection_settings_one_default;
            ALTER TABLE dc.connection_profile RENAME CONSTRAINT ck_connection_profile_soft_delete TO ck_connection_settings_soft_delete;
            ALTER TABLE dc.connection_profile RENAME CONSTRAINT pk_connection_profile TO pk_connection_settings;
            ALTER TABLE dc.connection_profile RENAME TO connection_settings;
            """);
}
