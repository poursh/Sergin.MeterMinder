using System.Data.Common;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.SharedKernel.Infrastracture.Data;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>Gives the model of a firmware copy a kind and a device standard, for the tests that start an object list from the standard's.</summary>
internal static class FirmwareStandardSeed
{
    /// <summary>What the Goldcard DCU standard lists for a gateway.</summary>
    public static IReadOnlyList<CosemObjectRow> GoldcardDcuRows(IServiceProvider services) =>
    [
        .. services.GetRequiredService<DeviceStandardRegistry>().ObjectsOf(GoldcardDcuStandard.StandardCode, DeviceKind.Gateway).Objects
            .Select(item => new CosemObjectRow(item.ClassId, item.Obis, item.Version)),
    ];

    public static async Task UseStandardAsync(IServiceProvider services, Guid firmware, DeviceStandardCode standard, string kind)
    {
        using IServiceScope scope = services.CreateScope();
        Guid model;
        using (DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync())
        {
            model = await connection.QuerySingleAsync<Guid>(
                """
                INSERT INTO dc.device_model (device_model_id, name, manufacturer_id, kind, source_occurred_at_utc)
                SELECT device_model_id, 'model', gen_random_uuid(), @kind, now() FROM dc.firmware_version WHERE firmware_version_id = @firmware
                ON CONFLICT (device_model_id) DO UPDATE SET kind = EXCLUDED.kind
                RETURNING device_model_id;
                """,
                new { firmware, kind });
        }

        scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().Insert(DeviceModelProfile.Open(new DeviceModelReference(model), standard));
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }
}
