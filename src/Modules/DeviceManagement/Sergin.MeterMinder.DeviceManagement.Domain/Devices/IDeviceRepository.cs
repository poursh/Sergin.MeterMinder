using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Domain.Repositories;

namespace Sergin.MeterMinder.DeviceManagement.Domain.Devices;
public interface IDeviceRepository : IRepository<Device, DeviceIntenralId>, IUniqueKeyRepository<DeviceId>
{
    Task<Device?> GetByDeviceId(DeviceId deviceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether any live device uses one of the manufacturer's live models — what
    /// <c>DeleteManufacturerCommandValidator</c> refuses a delete over. Deleted rows on either side are hidden
    /// by the soft-delete query filter.
    /// </summary>
    Task<bool> AnyUsingManufacturerAsync(ManufacturerId manufacturerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether any live device uses the model — what <c>RemoveDeviceModelCommandValidator</c> refuses a removal
    /// over. Deleted devices are hidden by the soft-delete query filter.
    /// </summary>
    Task<bool> AnyUsingModelAsync(DeviceModelInternalId modelId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether a live device other than <paramref name="exceptId"/> already uses <paramref name="key"/> —
    /// <c>IsTakenAsync</c> for an update, where the device's own unchanged id must not count. Advisory: the
    /// partial unique index <c>ix_device_device_id</c> is the guarantee.
    /// </summary>
    Task<bool> IsTakenByOtherAsync(DeviceId key, DeviceIntenralId exceptId, CancellationToken cancellationToken = default);

    /// <summary>
    /// How many live meters are registered under the gateway, in every scope: what refuses to delete the gateway or to make
    /// it a meter. A meter the caller cannot see still counts; a deleted one does not.
    /// </summary>
    Task<int> CountMetersOfGatewayAsync(DeviceIntenralId gatewayId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The kind of the device's model, or null when the caller cannot reach a live device with this id from the current scope.
    /// </summary>
    Task<DeviceKind?> GetKindAsync(DeviceIntenralId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the device is still stored at <paramref name="version"/>: lets a rule about what the device already holds
    /// step aside for the version conflict when the caller read an older one.
    /// </summary>
    Task<bool> IsAtVersionAsync(DeviceIntenralId id, RowVersion version, CancellationToken cancellationToken = default);
}
