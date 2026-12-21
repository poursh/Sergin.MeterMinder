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

    /// <summary>
    /// The state's name. An object is its class id and OBIS code; a row that differs only in its access modes is equal. Both
    /// tables hold an object once per owner (their primary keys), so equal counts with no missing row mean equal sets. The
    /// counts are of the rows: the read record's <c>object_count</c> may be stale. It reads every object of both lists, so a
    /// list query computes it only for the rows it answers, unless it filters by it.
    /// </summary>
    internal const string State =
        """
        CASE WHEN ol.firmware_version_id IS NULL THEN 'NoFirmwareList'
             WHEN rr.read_at_utc IS NULL THEN 'NotDiscovered'
             WHEN EXISTS (SELECT 1 FROM cn.firmware_cosem_object x WHERE x.firmware_version_id = ol.firmware_version_id
                          AND NOT EXISTS (SELECT 1 FROM cn.cosem_object y WHERE y.device_profile_id = p.id
                                          AND y.class_id = x.class_id AND y.obis = x.obis AND y.version = x.version))
               OR (SELECT count(*) FROM cn.cosem_object y WHERE y.device_profile_id = p.id)
                  <> (SELECT count(*) FROM cn.firmware_cosem_object x WHERE x.firmware_version_id = ol.firmware_version_id)
             THEN 'Differs' ELSE 'Matches' END
        """;
}
