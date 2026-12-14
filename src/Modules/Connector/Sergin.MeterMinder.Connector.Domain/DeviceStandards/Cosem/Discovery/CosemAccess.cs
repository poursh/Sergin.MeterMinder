namespace Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Discovery;

/// <summary>Reads the access modes an association's object list reports.</summary>
public static class CosemAccess
{
    private const ushort AssociationLnClassId = 15;
    private const string AssociationLnObis = "0-0:40.0.0.255";

    /// <summary>
    /// True when the mode allows a Get. Association LN version 0 to 2 uses the <c>attribute_access_mode</c> enumeration
    /// (read-only 1, read-write 3, authenticated-read-only 4, authenticated-read-write 6); version 3 uses the
    /// <c>attribute_access_mode</c> bit set, where bit 0 is read.
    /// </summary>
    /// <param name="associationVersion">The version of the association's own interface class.</param>
    /// <param name="mode">The access mode number the meter reported.</param>
    public static bool CanRead(byte associationVersion, byte mode) =>
        associationVersion < 3
            ? mode is 1 or 3 or 4 or 6
            : (mode & 1) == 1;

    /// <summary>
    /// The version of the association's own Association LN entry (class 15, <c>0-0:40.0.0.255</c>) in the list, else 0.
    /// </summary>
    /// <param name="objects">The meter's object list.</param>
    public static byte VersionOf(IReadOnlyList<CosemDiscoveredObject> objects) =>
        objects.FirstOrDefault(o => o.ClassId == AssociationLnClassId && o.Obis == AssociationLnObis)?.Version ?? 0;
}
