namespace Sergin.MeterMinder.DeviceManagement.Domain.Devices;

/// <summary>The reported-firmware rows. Every lookup returns tracked rows.</summary>
public interface IDeviceFirmwareReportRepository
{
    ValueTask<DeviceFirmwareReport?> GetAsync(DeviceIntenralId deviceId, CancellationToken cancellationToken = default);

    /// <summary>Whether a live device has this id, in any scope: a meter's report is not made by a user, so no scope applies.</summary>
    Task<bool> DeviceExistsAsync(DeviceIntenralId deviceId, CancellationToken cancellationToken = default);

    void Insert(DeviceFirmwareReport report);
}
