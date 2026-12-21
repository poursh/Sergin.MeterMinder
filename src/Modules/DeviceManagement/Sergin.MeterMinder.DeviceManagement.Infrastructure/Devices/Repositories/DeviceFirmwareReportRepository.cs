using Microsoft.EntityFrameworkCore;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Infrastructure.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Aggregates;

namespace Sergin.MeterMinder.DeviceManagement.Infrastructure.Devices.Repositories;

/// <summary>The reported-firmware rows. They are not aggregates, so this is not an <c>EfRepository</c>.</summary>
internal sealed class DeviceFirmwareReportRepository(IDeviceManagementDbContext dbContext) : IDeviceFirmwareReportRepository
{
    private DbSet<DeviceFirmwareReport> Reports => dbContext.Set<DeviceFirmwareReport>();

    public ValueTask<DeviceFirmwareReport?> GetAsync(DeviceIntenralId deviceId, CancellationToken cancellationToken = default)
        => Reports.FindAsync([deviceId], cancellationToken);

    // Deleted devices stay hidden by the soft-delete filter; only the scope filter is lifted.
    public Task<bool> DeviceExistsAsync(DeviceIntenralId deviceId, CancellationToken cancellationToken = default)
        => dbContext.Set<Device>().IgnoreQueryFilters([ScopeColumns.QueryFilterName]).AnyAsync(d => d.Id == deviceId, cancellationToken);

    public void Insert(DeviceFirmwareReport report) => Reports.Add(report);
}
