using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

/// <summary>Device Communication's copy of DeviceManagement's devices, models, firmware versions and manufacturers. Every lookup returns tracked rows.</summary>
public interface IDeviceRepository
{
    ValueTask<Device?> GetDeviceAsync(DeviceReference id, CancellationToken cancellationToken = default);

    ValueTask<DeviceModel?> GetModelAsync(DeviceModelReference id, CancellationToken cancellationToken = default);

    ValueTask<FirmwareVersion?> GetFirmwareAsync(FirmwareVersionReference id, CancellationToken cancellationToken = default);

    ValueTask<Manufacturer?> GetManufacturerAsync(ManufacturerReference id, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<DeviceReference, Device>> GetDevicesAsync(
        IReadOnlyCollection<DeviceReference> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<DeviceModelReference, DeviceModel>> GetModelsAsync(
        IReadOnlyCollection<DeviceModelReference> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<FirmwareVersionReference, FirmwareVersion>> GetFirmwareVersionsAsync(
        IReadOnlyCollection<FirmwareVersionReference> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<ManufacturerReference, Manufacturer>> GetManufacturersAsync(
        IReadOnlyCollection<ManufacturerReference> ids, CancellationToken cancellationToken = default);

    void Insert(Device device);

    void Insert(DeviceModel model);

    void Insert(FirmwareVersion firmware);

    void Insert(Manufacturer manufacturer);

    void Remove(Device device);
}
