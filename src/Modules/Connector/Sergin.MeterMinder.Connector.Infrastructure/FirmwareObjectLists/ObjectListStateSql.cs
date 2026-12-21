namespace Sergin.MeterMinder.Connector.Infrastructure.FirmwareObjectLists;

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
        LEFT JOIN cn.firmware_object_list ol ON ol.firmware_version_id = ef.firmware_version_id
        LEFT JOIN cn.device_object_list_read rr ON rr.device_profile_id = p.id
        """;

    /// <summary>The state's name. An object is its class id and OBIS code; a row that differs only in its access modes is equal.</summary>
    internal const string State =
        """
        CASE WHEN ol.firmware_version_id IS NULL THEN 'NoFirmwareList'
             WHEN rr.read_at_utc IS NULL THEN 'NotDiscovered'
             WHEN EXISTS (SELECT 1 FROM cn.firmware_cosem_object x WHERE x.firmware_version_id = ol.firmware_version_id
                          AND NOT EXISTS (SELECT 1 FROM cn.cosem_object y WHERE y.device_profile_id = p.id
                                          AND y.class_id = x.class_id AND y.obis = x.obis AND y.version = x.version))
               OR EXISTS (SELECT 1 FROM cn.cosem_object y WHERE y.device_profile_id = p.id
                          AND NOT EXISTS (SELECT 1 FROM cn.firmware_cosem_object x WHERE x.firmware_version_id = ol.firmware_version_id
                                          AND x.class_id = y.class_id AND x.obis = y.obis AND x.version = y.version))
             THEN 'Differs' ELSE 'Matches' END
        """;
}
