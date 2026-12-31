namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.FirmwareObjectLists;

/// <summary>
/// A device profile's object list state in SQL, computed at each read and never stored: the twin of
/// <c>ObjectListComparison</c>, tested with the same cases. It answers <c>ObjectListState</c>'s names.
/// </summary>
internal static class ObjectListStateSql
{
    /// <summary>
    /// The firmware's list (<c>ol</c>) and the read record (<c>rr</c>), each at most one row per profile. The query must have the
    /// profile as <c>p</c> and, joined before, the live copy of its expected firmware as <c>ef</c>: with no live copy the
    /// firmware's list counts as absent.
    /// </summary>
    internal const string Joins =
        """
        LEFT JOIN dc.firmware_object_list ol ON ol.firmware_version_id = ef.firmware_version_id
        LEFT JOIN dc.device_object_list_read rr ON rr.device_profile_id = p.id
        """;

    /// <summary>
    /// The state's name. An object is its class id, OBIS code and version; access modes never count. It compares the stored
    /// fingerprints (<c>objects_fingerprint</c>), which the migration <c>AddObjectListFingerprints</c> keeps equal to
    /// <c>dc.object_list_fingerprint</c> over each owner's rows with triggers, so it reads no object row and costs the same for
    /// every list size: a list query may filter and count by it.
    /// </summary>
    internal const string State =
        """
        CASE WHEN ol.firmware_version_id IS NULL THEN 'NoFirmwareList'
             WHEN rr.read_at_utc IS NULL THEN 'NotDiscovered'
             WHEN ol.objects_fingerprint <> rr.objects_fingerprint THEN 'Differs'
             ELSE 'Matches' END
        """;
}
