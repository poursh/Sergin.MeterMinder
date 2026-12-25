using Microsoft.EntityFrameworkCore;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.DeviceManagement.Infrastructure.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Aggregates;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Repositories;

namespace Sergin.MeterMinder.DeviceManagement.Infrastructure.Manufacturers.Repositories;

internal class ManufacturerRepository(IDeviceManagementDbContext dbContext)
    : EfRepository<Manufacturer, ManufacturerId>(dbContext), IManufacturerRepository
{
    public Task<Manufacturer?> GetWithModelsAsync(ManufacturerId id, CancellationToken cancellationToken = default)
    {
        return Set.Include(m => m.Models).ThenInclude(model => model.Firmware).SingleOrDefaultAsync(m => m.Id == id, cancellationToken);
    }

    // Through the aggregate's own Set rather than dbContext.Set<DeviceModel>(): capturing the primary-constructor
    // parameter that is also passed to the base is CS9107, an error under TreatWarningsAsErrors. EF translates
    // the SelectMany into an EXISTS over dm.manufacturer joined to dm.device_model — same answer, since the FK is
    // NOT NULL — and nothing is loaded.
    public Task<bool> ModelExistsAsync(DeviceModelInternalId id, CancellationToken cancellationToken = default)
    {
        return Set.SelectMany(m => m.Models).AnyAsync(model => model.Id == id, cancellationToken);
    }

    public Task<DeviceKind?> GetModelKindAsync(DeviceModelInternalId id, CancellationToken cancellationToken = default)
    {
        return Set.SelectMany(m => m.Models)
            .Where(model => model.Id == id)
            .Select(model => (DeviceKind?)model.Kind)
            .SingleOrDefaultAsync(cancellationToken);
    }

    // Live firmware of a live model: the soft-delete filter hides a removed version or model on both hops.
    public Task<bool> FirmwareBelongsToModelAsync(
        FirmwareVersionId firmwareId, DeviceModelInternalId modelId, CancellationToken cancellationToken = default)
    {
        return Set.SelectMany(m => m.Models)
            .Where(model => model.Id == modelId)
            .SelectMany(model => model.Firmware)
            .AnyAsync(version => version.Id == firmwareId, cancellationToken);
    }

    // Every scope, deleted devices still hidden: a version expected by a device the caller cannot see is still in use.
    public Task<bool> AnyDeviceExpectingFirmwareAsync(FirmwareVersionId firmwareId, CancellationToken cancellationToken = default)
    {
        return SetOf<Device>()
            .IgnoreQueryFilters([ScopeColumns.QueryFilterName])
            .AnyAsync(d => d.ExpectedFirmwareId == firmwareId, cancellationToken);
    }
}
