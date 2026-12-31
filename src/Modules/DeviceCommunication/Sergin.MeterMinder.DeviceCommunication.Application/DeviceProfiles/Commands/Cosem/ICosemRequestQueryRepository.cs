using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>The COSEM commands page's reads, in raw SQL. Every read skips retired (soft-deleted) profiles.</summary>
public interface ICosemRequestQueryRepository
{
    /// <summary>The live profile of DeviceManagement device <paramref name="dmDeviceId"/>, or null when it has none.</summary>
    Task<CosemProfileRow?> GetProfileByDeviceAsync(Guid dmDeviceId, CancellationToken cancellationToken = default);

    /// <summary>The DeviceManagement device of live profile <paramref name="id"/>, or null when the profile is not live.</summary>
    Task<Guid?> GetDmDeviceIdAsync(DeviceProfileId id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Page <paramref name="page"/> (1-based) of the profile's requests, newest first, their count, and the current request:
    /// the one a run item of <paramref name="runId"/> queued when a run is given, else the newest.
    /// </summary>
    Task<CosemRequestPage> GetRequestsAsync(
        DeviceProfileId id, Guid? runId, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// The newest successful Get of each attribute of the object of class <paramref name="classId"/> with <paramref name="obis"/>
    /// (<c>A-B:C.D.E.F</c>), by attribute index. Rows stored with the dotted spelling of the code are found too.
    /// </summary>
    Task<IReadOnlyList<CosemAttributeValue>> GetLatestValuesAsync(
        DeviceProfileId id, ushort classId, string obis, CancellationToken cancellationToken = default);

    /// <summary>
    /// The object list stored for the live profile, with when and under which firmware it was read, and the list of the firmware
    /// the device expects; null when the profile is not live.
    /// </summary>
    Task<CosemObjectListRow?> GetObjectListAsync(DeviceProfileId id, CancellationToken cancellationToken = default);
}
