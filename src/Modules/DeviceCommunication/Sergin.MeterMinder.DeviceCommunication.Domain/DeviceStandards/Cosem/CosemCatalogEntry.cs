using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;
using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;

/// <summary>One request a device standard offers: the object, the attribute or method, and how it is sent.</summary>
/// <param name="Key">The stable key; texts are keyed by it.</param>
/// <param name="ClassId">The COSEM interface class id.</param>
/// <param name="Obis">The logical name in the <c>A-B:C.D.E.F</c> form.</param>
/// <param name="Operation">Get, Set or Action.</param>
/// <param name="Index">The attribute index (Get, Set) or the method index (Action).</param>
/// <param name="ValueKind">Where the sent value comes from.</param>
/// <param name="Confirm">True when the operator must confirm before it is sent.</param>
/// <param name="LabelKey">The key of the text that names the request; null when the page's own table names it by <paramref name="Key"/>.</param>
/// <param name="ConfirmKey">The key of the text the operator confirms; null when the page's own table has it.</param>
/// <param name="Shape">What the entered value is made of; given for <see cref="CosemValueKind.Shaped"/> alone.</param>
/// <param name="Strong">True when the operator must also type the device's name: the request can cut the device off or lose what it keeps.</param>
public sealed record CosemCatalogEntry(
    string Key,
    ushort ClassId,
    string Obis,
    CosemOperation Operation,
    byte Index,
    CosemValueKind ValueKind,
    bool Confirm,
    string? LabelKey = null,
    string? ConfirmKey = null,
    CosemShape? Shape = null,
    bool Strong = false) : IValueObject;
