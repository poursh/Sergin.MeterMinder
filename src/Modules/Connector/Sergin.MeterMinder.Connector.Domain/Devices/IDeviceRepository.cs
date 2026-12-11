using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.Connector.Domain.Devices;

/// <summary>The Connector's copy of DeviceManagement's devices, models and manufacturers. Every lookup returns tracked rows.</summary>
public interface IDeviceRepository
{
    ValueTask<Device?> GetDeviceAsync(DeviceReference id, CancellationToken cancellationToken = default);

    ValueTask<DeviceModel?> GetModelAsync(DeviceModelReference id, CancellationToken cancellationToken = default);

    ValueTask<Manufacturer?> GetManufacturerAsync(ManufacturerReference id, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<DeviceReference, Device>> GetDevicesAsync(
        IReadOnlyCollection<DeviceReference> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<DeviceModelReference, DeviceModel>> GetModelsAsync(
        IReadOnlyCollection<DeviceModelReference> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<ManufacturerReference, Manufacturer>> GetManufacturersAsync(
        IReadOnlyCollection<ManufacturerReference> ids, CancellationToken cancellationToken = default);

    void Insert(Device device);

    void Insert(DeviceModel model);

    void Insert(Manufacturer manufacturer);

    void Remove(Device device);
}
