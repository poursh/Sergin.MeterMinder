using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;

/// <summary>One request a device standard offers: the object, the attribute or method, and how it is sent.</summary>
/// <param name="Key">The stable key; texts are keyed by it.</param>
/// <param name="ClassId">The COSEM interface class id.</param>
/// <param name="Obis">The logical name in the <c>A-B:C.D.E.F</c> form.</param>
/// <param name="Operation">Get, Set or Action.</param>
/// <param name="Index">The attribute index (Get, Set) or the method index (Action).</param>
/// <param name="ValueKind">Where the sent value comes from.</param>
/// <param name="Confirm">True when the operator must confirm before it is sent.</param>
public sealed record CosemCatalogEntry(
    string Key,
    ushort ClassId,
    string Obis,
    CosemOperation Operation,
    byte Index,
    CosemValueKind ValueKind,
    bool Confirm) : IValueObject;
