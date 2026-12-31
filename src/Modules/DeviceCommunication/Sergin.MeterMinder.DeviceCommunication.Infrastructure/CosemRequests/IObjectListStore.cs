namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;

/// <summary>
/// A meter's stored object list (<c>dc.cosem_object</c>) and its read record (<c>dc.device_object_list_read</c>). The automatic
/// read after a connection asks <see cref="FindDueAsync"/>, then stores the answer or records the failure.
/// </summary>
public interface IObjectListStore
{
    /// <summary>The reported firmware an automatic read should run under, or null when none is due.</summary>
    Task<string?> FindDueAsync(Guid profileId, DateTime connectedAtUtc, DateTime utcNow, CancellationToken cancellationToken);

    /// <summary>Replaces the profile's rows and read record in one transaction. False when the answer is malformed; nothing changes then.</summary>
    Task<bool> StoreAsync(Guid profileId, string resultXml, DateTime connectedAtUtc, DateTime readAtUtc, CancellationToken cancellationToken);

    /// <summary>Records a failed automatic read beside the last good one.</summary>
    Task RecordFailureAsync(Guid profileId, string firmware, DateTime failedAtUtc, CancellationToken cancellationToken);
}
