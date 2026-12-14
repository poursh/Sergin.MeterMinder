using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.Connector.Infrastructure.CosemRequests;

/// <summary>A claimed COSEM request: the meter, and what to send it.</summary>
/// <param name="Obis">As stored, <c>A-B:C.D.E.F</c>.</param>
/// <param name="Index">The attribute (Get, Set) or method (Action).</param>
/// <param name="ValueXml">The data element for Set and Action, or <see cref="Application.Cosem.CosemData.HesTimeNowMarker"/>.</param>
/// <param name="AccessSelector">The selective access of a Get (1 range, 2 entries), or null for a plain Get.</param>
/// <param name="AccessXml">The access parameters' data element that goes with <paramref name="AccessSelector"/>.</param>
public sealed record CosemWork(
    Guid Id,
    string LogicalDeviceName,
    CosemOperation Operation,
    ushort ClassId,
    string Obis,
    byte Index,
    string? ValueXml,
    byte? AccessSelector = null,
    string? AccessXml = null);
