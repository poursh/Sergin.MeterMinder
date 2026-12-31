namespace Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;

/// <summary>Where a <see cref="CosemRequest"/> is. Stored as lower-case text; the unfinished-request index filters on it.</summary>
public enum CosemRequestStatus
{
    /// <summary>Queued; no Connector has taken it yet.</summary>
    Pending,

    /// <summary>A Connector took it and is talking to the meter.</summary>
    Claimed,

    /// <summary>The meter answered and the answer was a success.</summary>
    Succeeded,

    /// <summary>The meter refused, or the Connector could not finish.</summary>
    Failed,

    /// <summary>No Connector took it in time.</summary>
    Expired,

    /// <summary>The person cancelled it before a Connector took it.</summary>
    Cancelled,
}
