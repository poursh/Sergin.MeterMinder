using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Domain.Repositories;

namespace Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;

public interface IManufacturerRepository : IRepository<Manufacturer, ManufacturerId>
{
    /// <summary>
    /// The aggregate with its <see cref="Manufacturer.Models"/> and each model's firmware versions loaded — what
    /// <see cref="Manufacturer.AddModel"/> and the firmware methods need, and what a removal needs to raise one event
    /// per firmware version. <c>GetAsync</c> is a <c>FindAsync</c>, which loads no navigation.
    /// </summary>
    Task<Manufacturer?> GetWithModelsAsync(ManufacturerId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether any manufacturer has this model — a <c>SELECT EXISTS</c> on <c>dm.device_model</c>, nothing
    /// loaded. The one place a model is looked up from outside its aggregate: <c>CreateDeviceCommandValidator</c>.
    /// </summary>
    Task<bool> ModelExistsAsync(DeviceModelInternalId id, CancellationToken cancellationToken = default);

    /// <summary>The kind of a live model, or null when there is none: what <c>UpdateDeviceCommandValidator</c> compares a device's kind with.</summary>
    Task<DeviceKind?> GetModelKindAsync(DeviceModelInternalId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the firmware version is a live version of the live model — a <c>SELECT EXISTS</c>, nothing loaded. What
    /// <c>SetDeviceExpectedFirmwareCommandValidator</c> checks a device's expected firmware against.
    /// </summary>
    Task<bool> FirmwareBelongsToModelAsync(
        FirmwareVersionId firmwareId, DeviceModelInternalId modelId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether any live device, in any scope, expects the firmware version — what <c>RemoveFirmwareVersionCommandValidator</c>
    /// refuses a removal over. A device the caller cannot see still expects it; a deleted device does not.
    /// </summary>
    Task<bool> AnyDeviceExpectingFirmwareAsync(FirmwareVersionId firmwareId, CancellationToken cancellationToken = default);
}
