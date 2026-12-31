namespace Sergin.MeterMinder.DeviceCommunication.Application;

public interface IDeviceCommunicationUnitOfWork : IUnitOfWork
{
    /// <summary>The unique index over a gateway, a network id and a physical address, as a refused save names it.</summary>
    const string GatewayAddressIndex = "ix_device_profile_gateway_address";

    /// <summary>
    /// Saves, answering <see langword="false"/> instead of throwing when another writer got there since the caller checked:
    /// a device profile unique index (<c>ix_device_profile_*</c>: the device, the name, the system title or the address under a gateway) or a copy's
    /// primary key (<c>pk_device</c>, <c>pk_device_model</c>, <c>pk_manufacturer</c>) refuses a row, or a copied row the
    /// caller loaded was written or dropped meanwhile (each copy's source time is a concurrency token). Nothing is saved
    /// then, and the change tracker is cleared. Any other failure still throws.
    /// </summary>
    Task<bool> TrySaveSyncAsync(CancellationToken cancellationToken = default);
}
