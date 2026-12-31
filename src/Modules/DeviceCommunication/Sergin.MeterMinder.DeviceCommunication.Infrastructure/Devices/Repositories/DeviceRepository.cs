using Microsoft.EntityFrameworkCore;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Devices.Repositories;

/// <summary>The copy of DeviceManagement's names. Its rows are not aggregates, so this is not an <c>EfRepository</c>.</summary>
internal sealed class DeviceRepository(IDeviceCommunicationDbContext dbContext) : IDeviceRepository
{
    private DbSet<Device> Devices => dbContext.Set<Device>();

    private DbSet<DeviceModel> Models => dbContext.Set<DeviceModel>();

    private DbSet<FirmwareVersion> FirmwareVersions => dbContext.Set<FirmwareVersion>();

    private DbSet<Manufacturer> Manufacturers => dbContext.Set<Manufacturer>();

    public ValueTask<Device?> GetDeviceAsync(DeviceReference id, CancellationToken cancellationToken = default)
        => Devices.FindAsync([id], cancellationToken);

    public ValueTask<DeviceModel?> GetModelAsync(DeviceModelReference id, CancellationToken cancellationToken = default)
        => Models.FindAsync([id], cancellationToken);

    public ValueTask<FirmwareVersion?> GetFirmwareAsync(FirmwareVersionReference id, CancellationToken cancellationToken = default)
        => FirmwareVersions.FindAsync([id], cancellationToken);

    public ValueTask<Manufacturer?> GetManufacturerAsync(ManufacturerReference id, CancellationToken cancellationToken = default)
        => Manufacturers.FindAsync([id], cancellationToken);

    public async Task<IReadOnlyDictionary<DeviceReference, Device>> GetDevicesAsync(
        IReadOnlyCollection<DeviceReference> ids, CancellationToken cancellationToken = default)
        => await Devices.Where(d => ids.Contains(d.DeviceId)).ToDictionaryAsync(d => d.DeviceId, cancellationToken);

    public async Task<IReadOnlyDictionary<DeviceModelReference, DeviceModel>> GetModelsAsync(
        IReadOnlyCollection<DeviceModelReference> ids, CancellationToken cancellationToken = default)
        => await Models.Where(m => ids.Contains(m.DeviceModelId)).ToDictionaryAsync(m => m.DeviceModelId, cancellationToken);

    public async Task<IReadOnlyDictionary<FirmwareVersionReference, FirmwareVersion>> GetFirmwareVersionsAsync(
        IReadOnlyCollection<FirmwareVersionReference> ids, CancellationToken cancellationToken = default)
        => await FirmwareVersions.Where(f => ids.Contains(f.FirmwareVersionId)).ToDictionaryAsync(f => f.FirmwareVersionId, cancellationToken);

    public async Task<IReadOnlyDictionary<ManufacturerReference, Manufacturer>> GetManufacturersAsync(
        IReadOnlyCollection<ManufacturerReference> ids, CancellationToken cancellationToken = default)
        => await Manufacturers.Where(m => ids.Contains(m.ManufacturerId)).ToDictionaryAsync(m => m.ManufacturerId, cancellationToken);

    public void Insert(Device device) => Devices.Add(device);

    public void Insert(DeviceModel model) => Models.Add(model);

    public void Insert(FirmwareVersion firmware) => FirmwareVersions.Add(firmware);

    public void Insert(Manufacturer manufacturer) => Manufacturers.Add(manufacturer);

    public void Remove(Device device) => Devices.Remove(device);
}
