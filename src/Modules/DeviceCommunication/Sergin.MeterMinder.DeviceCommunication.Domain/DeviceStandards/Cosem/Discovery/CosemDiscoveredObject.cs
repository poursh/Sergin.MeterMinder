using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;

/// <summary>
/// One right in an association's object list: an attribute or method index with its access mode
/// (Blue Book, COSEM interface class Association LN, <c>attribute_access_descriptor</c> and <c>method_access_descriptor</c>).
/// </summary>
/// <param name="Index">The attribute or method index.</param>
/// <param name="Mode">The access mode number the meter reported.</param>
/// <param name="Selectors">
/// The attribute's <c>access_selectors</c>, as the meter listed them; null when it listed none, or when the list was stored
/// before they were kept. Null says nothing about what the meter accepts.
/// </param>
public sealed record CosemAccessItem(byte Index, byte Mode, IReadOnlyList<byte>? Selectors = null) : IValueObject
{
    // A list compares by reference, which would make two equal rights differ.
    public bool Equals(CosemAccessItem? other) =>
        other is not null && Index == other.Index && Mode == other.Mode
        && (Selectors is null ? other.Selectors is null : other.Selectors is not null && Selectors.SequenceEqual(other.Selectors));

    public override int GetHashCode() => HashCode.Combine(Index, Mode, Selectors?.Count);
}

/// <summary>
/// An object the meter listed in its association's <c>object_list</c> (Blue Book, Association LN, <c>object_list_element</c>).
/// </summary>
/// <param name="ClassId">The COSEM interface class id.</param>
/// <param name="Version">The interface class version.</param>
/// <param name="Obis">The logical name, written <c>A-B:C.D.E.F</c>.</param>
/// <param name="Attributes">The attribute rights the association grants.</param>
/// <param name="Methods">The method rights the association grants.</param>
public sealed record CosemDiscoveredObject(
    ushort ClassId,
    byte Version,
    string Obis,
    IReadOnlyList<CosemAccessItem> Attributes,
    IReadOnlyList<CosemAccessItem> Methods) : IValueObject;
