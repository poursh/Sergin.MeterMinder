using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The device profile table after the meter-to-device rename: <c>dc.meter_profile</c> is gone, and the table, its key, its
/// indexes and its constraints carry the device profile names. The unique indexes' prefix matters beyond naming:
/// <c>IDeviceCommunicationUnitOfWork.TrySaveSyncAsync</c> recognises a race by it.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceProfileSchemaTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task Table_IsDeviceProfile()
    {
        Assert.Equal("dc.device_profile", await ScalarAsync("SELECT to_regclass('dc.device_profile')::text;"));
        Assert.Null(await ScalarAsync("SELECT to_regclass('dc.meter_profile')::text;"));
    }

    [Fact]
    public async Task Indexes_CarryTheDeviceProfilePrefix()
    {
        IReadOnlyCollection<string> indexes =
            await NamesAsync("SELECT indexname FROM pg_indexes WHERE schemaname = 'dc' AND tablename = 'device_profile';");

        Assert.Equal(
            [
                "ix_device_profile_connection_profile_id",
                "ix_device_profile_device_id",
                "ix_device_profile_device_model_id",
                "ix_device_profile_expected_firmware_id",
                "ix_device_profile_gateway_address",
                "ix_device_profile_gateway_device_id",
                "ix_device_profile_logical_device_name",
                "ix_device_profile_system_title",
                "pk_device_profile",
            ],
            indexes.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Constraints_AreRenamed()
    {
        IReadOnlyCollection<string> constraints =
            await NamesAsync("SELECT conname FROM pg_constraint WHERE conrelid = 'dc.device_profile'::regclass;");

        Assert.Contains("ck_device_profile_soft_delete", constraints);
        Assert.Contains("fk_device_profile_connection_profile_connection_profile_id", constraints);
        Assert.DoesNotContain(constraints, name => name.Contains("meter", StringComparison.Ordinal));
    }

    private async Task<string?> ScalarAsync(string sql)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
#pragma warning disable CA2100 // A literal statement from this class.
        command.CommandText = sql;
#pragma warning restore CA2100
        return await command.ExecuteScalarAsync() as string;
    }

    private async Task<IReadOnlyCollection<string>> NamesAsync(string sql)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
#pragma warning disable CA2100 // A literal statement from this class.
        command.CommandText = sql;
#pragma warning restore CA2100
        await using DbDataReader reader = await command.ExecuteReaderAsync();
        var names = new List<string>();
        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }
}
