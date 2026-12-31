using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;
using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;

/// <summary>A COSEM interface class, keyed by its class id, and by its version where the versions differ: the attributes and methods the Blue Book defines.</summary>
/// <param name="ClassId">The COSEM interface class id.</param>
/// <param name="Key">The Blue Book class name, for example <c>profile-generic</c>.</param>
/// <param name="Attributes">The attributes, by ascending index.</param>
/// <param name="Methods">The methods, by ascending index.</param>
/// <param name="Version">The one version these rows are of; null when they serve every version.</param>
public sealed record CosemInterfaceClass(
    ushort ClassId,
    string Key,
    IReadOnlyList<CosemAttributeDefinition> Attributes,
    IReadOnlyList<CosemMethodDefinition> Methods,
    byte? Version = null) : IValueObject;

/// <summary>An attribute of an interface class.</summary>
/// <param name="Index">The attribute index.</param>
/// <param name="Name">The Blue Book attribute name.</param>
/// <param name="DataType">The Blue Book data type text, for example <c>long</c> or <c>octet-string</c>.</param>
/// <param name="Static">True when the value does not change by itself.</param>
/// <param name="NeedsSelectiveAccess">True when a plain Get is refused and a selective access is needed.</param>
/// <param name="Shape">What the answer of a Get is made of; null to show it as the page shows its data type.</param>
/// <param name="ByMeter">True when the attribute is read by meter and date, and in no other way.</param>
public sealed record CosemAttributeDefinition(
    byte Index,
    string Name,
    string DataType,
    bool Static,
    bool NeedsSelectiveAccess = false,
    CosemShape? Shape = null,
    bool ByMeter = false) : IValueObject;

/// <summary>A method of an interface class.</summary>
/// <param name="Index">The method index.</param>
/// <param name="Name">The Blue Book method name.</param>
/// <param name="HelpKey">The key of the text that says what the method does; null when the page's own table says it.</param>
/// <param name="NeedsData">True when the method takes data of its own, so integer 0 would be a guess: the page does not run it.</param>
public sealed record CosemMethodDefinition(byte Index, string Name, string? HelpKey = null, bool NeedsData = false) : IValueObject;
