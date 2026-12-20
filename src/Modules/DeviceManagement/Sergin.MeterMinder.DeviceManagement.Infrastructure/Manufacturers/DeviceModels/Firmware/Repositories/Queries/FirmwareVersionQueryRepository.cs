using System.Data.Common;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Infrastracture.Data;

namespace Sergin.MeterMinder.DeviceManagement.Infrastructure.Manufacturers.DeviceModels.Firmware.Repositories.Queries;

/// <summary>
/// The read side of the <c>FirmwareVersion</c> entity: raw SQL over <c>dm.firmware_version</c>. Writes go through
/// <c>Manufacturer.AddFirmware</c> and <c>ManufacturerRepository</c> only.
/// </summary>
internal sealed class FirmwareVersionQueryRepository(IDbConnectionFactory connectionFactory) : IGetFirmwareVersionListQueryRepository
{
    // Every read filters deleted_at_utc IS NULL on the tables it reads: raw SQL is not reached by EF's soft-delete query
    // filter. Keyed by both ids, so a model addressed under the wrong manufacturer lists nothing. The newest release
    // comes first and a version with no date last, then by text for a stable order.
    //
    // devicesExpecting counts live devices of every scope, not only the caller's reach: it is the figure that decides
    // whether the version can be removed, which no scope narrows.
    public async Task<IReadOnlyList<FirmwareVersionListItem>> GetListAsync(
        ManufacturerId manufacturerId, DeviceModelInternalId deviceModelId, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            """
            SELECT f.id, f.version, f.release_date AS releaseDate, f.note, (SELECT count(*) FROM dm.device d
                    WHERE d.expected_firmware_id = f.id AND d.deleted_at_utc IS NULL)::int AS devicesExpecting
            FROM dm.firmware_version f
            JOIN dm.device_model dm_ ON dm_.id = f.device_model_id
            WHERE f.device_model_id = @DeviceModelId AND dm_.manufacturer_id = @ManufacturerId
              AND f.deleted_at_utc IS NULL AND dm_.deleted_at_utc IS NULL
            ORDER BY f.release_date DESC NULLS LAST, f.version, f.id;
            """;

        IEnumerable<FirmwareVersionListItem> rows = await connection.QueryAsync<FirmwareVersionListItem>(
            query, new { DeviceModelId = deviceModelId.Value, ManufacturerId = manufacturerId.Value });

        return [.. rows];
    }
}
