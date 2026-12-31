using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;

/// <summary>
/// One GET, SET or ACTION queued for a meter. A plain table, not an aggregate: no audit, soft delete or version, because the
/// row is its own record of who asked and what came back. Every status change is a conditional update on the expected
/// status, which is the concurrency rule between the task, the Connector and a cancel; the row has no behaviour of its own.
/// </summary>
public sealed class CosemRequest
{
    private CosemRequest() { }

    public Guid Id { get; private set; }

    public DeviceProfileId DeviceProfileId { get; private set; } = default!;

    public Guid DmDeviceId { get; private set; }

    /// <summary>Copied from the profile when the row is written: the Connector finds the meter's connection by it.</summary>
    public string LogicalDeviceName { get; private set; } = default!;

    public Guid TaskRunId { get; private set; }

    /// <summary>Unique: one row per run item makes the task idempotent.</summary>
    public Guid TaskRunItemId { get; private set; }

    public CosemOperation Operation { get; private set; }

    public int ClassId { get; private set; }

    public string Obis { get; private set; } = default!;

    public int Index { get; private set; }

    /// <summary>The catalog key; null for a free-form request.</summary>
    public string? CatalogEntry { get; private set; }

    /// <summary>The data element sent, or its protected text when <see cref="ValueProtected"/>.</summary>
    public string? ValueXml { get; private set; }

    /// <summary>True when the value holds a secret and is stored protected.</summary>
    public bool ValueProtected { get; private set; }

    /// <summary>The DLMS selective-access selector (1 range, 2 entry) for a profile-buffer read; null reads the whole attribute.</summary>
    public byte? AccessSelector { get; private set; }

    /// <summary>The selector's access parameters as xDLMS XML; null when there is no selector.</summary>
    public string? AccessXml { get; private set; }

    public CosemRequestStatus Status { get; private set; }

    /// <summary>The DLMS data-access-result or action-result, as text.</summary>
    public string? ResultCode { get; private set; }

    public string? ResultXml { get; private set; }

    public string? Error { get; private set; }

    public Guid RequestedByUserId { get; private set; }

    public DateTime RequestedAtUtc { get; private set; }

    public DateTime? ClaimedAtUtc { get; private set; }

    /// <summary>The Connector instance name.</summary>
    public string? ClaimedBy { get; private set; }

    public DateTime? CompletedAtUtc { get; private set; }

    /// <summary>
    /// The database's time at which a Connector last said it can still reach the gateway of this unfinished request's meter
    /// (while it waits for a slot there, or is being sent). Null for a request that never went through a gateway.
    /// </summary>
    public DateTime? LastSeenAtUtc { get; private set; }

    public static CosemRequest Queue(
        DeviceProfileId deviceProfileId,
        Guid dmDeviceId,
        string logicalDeviceName,
        Guid taskRunId,
        Guid taskRunItemId,
        CosemOperation operation,
        int classId,
        string obis,
        int index,
        string? catalogEntry,
        string? valueXml,
        Guid requestedByUserId,
        DateTime requestedAtUtc,
        byte? accessSelector = null,
        string? accessXml = null,
        bool valueProtected = false)
    {
        Guard.Against.Null(deviceProfileId);
        Guard.Against.NullOrWhiteSpace(logicalDeviceName);
        Guard.Against.NullOrWhiteSpace(obis);

        return new CosemRequest
        {
            Id = Guid.CreateVersion7(),
            DeviceProfileId = deviceProfileId,
            DmDeviceId = dmDeviceId,
            LogicalDeviceName = logicalDeviceName,
            TaskRunId = taskRunId,
            TaskRunItemId = taskRunItemId,
            Operation = operation,
            ClassId = classId,
            Obis = obis,
            Index = index,
            CatalogEntry = catalogEntry,
            ValueXml = valueXml,
            ValueProtected = valueProtected,
            AccessSelector = accessSelector,
            AccessXml = accessXml,
            Status = CosemRequestStatus.Pending,
            RequestedByUserId = requestedByUserId,
            RequestedAtUtc = requestedAtUtc,
        };
    }
}
