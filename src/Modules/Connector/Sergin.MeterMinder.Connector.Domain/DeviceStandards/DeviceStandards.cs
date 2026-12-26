using System.Diagnostics.CodeAnalysis;
using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.Connector.Domain.DeviceStandards;

/// <summary>The device standards by code.</summary>
public static class DeviceStandards
{
    internal const ushort ClockClassId = 8;
    private const ushort AssociationClassId = 15;

    public static IDeviceStandard Generic { get; } = new GenericStandard();

    public static IDeviceStandard Fid2 { get; } = new Fid2Standard();

    public static IDeviceStandard GoldcardDcu { get; } = new GoldcardDcuStandard();

    public static IReadOnlyList<IDeviceStandard> All { get; } = [Generic, Fid2, GoldcardDcu];

    /// <exception cref="InvalidOperationException">No standard has the code.</exception>
    public static IDeviceStandard Get(DeviceStandardCode code)
        => TryGet(code, out IDeviceStandard? standard) ? standard : throw new InvalidOperationException($"Unknown device standard code '{code}'.");

    public static bool TryGet(DeviceStandardCode code, [NotNullWhen(true)] out IDeviceStandard? standard)
    {
        standard = All.FirstOrDefault(item => item.Code == code);

        return standard is not null;
    }

    /// <summary>
    /// The requests the standard offers for a device of <paramref name="kind"/>. A gateway measures and switches nothing: of a
    /// meter's catalog it has the clock only.
    /// </summary>
    public static CosemCatalog CatalogOf(DeviceStandardCode code, DeviceKind kind)
        => kind == DeviceKind.Gateway
            ? new CosemCatalog(Get(code).Catalog.Entries.Where(entry => entry.ClassId == ClockClassId))
            : Get(code).Catalog;

    /// <summary>The objects the standard lists for a device of <paramref name="kind"/>: for a gateway its association and its clock.</summary>
    public static CosemObjectList ObjectsOf(DeviceStandardCode code, DeviceKind kind)
        => kind == DeviceKind.Gateway
            ? new CosemObjectList(Get(code).Objects.Objects.Where(item => item.ClassId is ClockClassId or AssociationClassId))
            : Get(code).Objects;
}
