using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;
using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;

/// <summary>One COSEM object a device standard lists: what it is and which interface class version it implements.</summary>
/// <param name="Key">The stable key, such as <c>register.voltage-l1</c>.</param>
/// <param name="ClassId">The COSEM interface class id.</param>
/// <param name="Version">The interface class version the meter implements.</param>
/// <param name="Obis">The logical name in the <c>A-B:C.D.E.F</c> form.</param>
/// <param name="NameKey">The key of the text that names the object to a person; null when the page's own table names it by <paramref name="Key"/>.</param>
/// <param name="Attributes">The attributes to show in place of the class's; null to show the class's own.</param>
/// <param name="Methods">The methods to show in place of the class's; null to show the class's own, or none when <paramref name="Attributes"/> is given.</param>
public sealed record CosemObjectDefinition(
    string Key,
    ushort ClassId,
    byte Version,
    string Obis,
    string? NameKey = null,
    IReadOnlyList<CosemAttributeDefinition>? Attributes = null,
    IReadOnlyList<CosemMethodDefinition>? Methods = null) : IValueObject
{
    /// <summary>True when the object lists its own attributes or methods, which then stand in place of its class's.</summary>
    public bool HasOwnRows => Attributes is not null || Methods is not null;
}
