namespace Sergin.MeterMinder.Connector.Application;

public interface IConnectorUnitOfWork : IUnitOfWork
{
    /// <summary>
    /// Saves, answering <see langword="false"/> instead of throwing when a device profile unique index (<c>ix_device_profile_*</c>:
    /// the device, the name or the system title) refuses a row, which means another writer opened or named a profile since
    /// the caller checked. Nothing is saved then, and the change tracker is cleared. Any other failure still throws.
    /// </summary>
    Task<bool> TrySaveDeviceProfilesAsync(CancellationToken cancellationToken = default);
}
