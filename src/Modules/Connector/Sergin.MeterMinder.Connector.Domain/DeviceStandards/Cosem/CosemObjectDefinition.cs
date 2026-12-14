using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;

/// <summary>One COSEM object a device standard lists: what it is and which interface class version it implements.</summary>
/// <param name="Key">The stable key, such as <c>register.voltage-l1</c>.</param>
/// <param name="ClassId">The COSEM interface class id.</param>
/// <param name="Version">The interface class version the meter implements.</param>
/// <param name="Obis">The logical name in the <c>A-B:C.D.E.F</c> form.</param>
public sealed record CosemObjectDefinition(string Key, ushort ClassId, byte Version, string Obis) : IValueObject;
