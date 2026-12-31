using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;

/// <summary>A claimed COSEM request: the meter, and what to send it.</summary>
/// <param name="Obis">As stored, <c>A-B:C.D.E.F</c>.</param>
/// <param name="Index">The attribute (Get, Set) or method (Action).</param>
/// <param name="ValueXml">The data element for Set and Action, or <see cref="Application.Cosem.CosemData.HesTimeNowMarker"/>.</param>
/// <param name="AccessSelector">The selective access of a Get (1 range, 2 entries), or null for a plain Get.</param>
/// <param name="AccessXml">The access parameters' data element that goes with <paramref name="AccessSelector"/>.</param>
/// <param name="GatewayName">
/// The gateway the claim took a slot of: the meter's, or the device itself when it is a gateway. Null for a device claimed by its
/// own connection.
/// </param>
/// <param name="ValueIsProtected">True when <paramref name="ValueXml"/> is protected: <see cref="CosemWorkSecrets.Open"/> opens it to be sent.</param>
/// <param name="Standard">The code of the device's standard, which knows what in an answer is secret. Null when its model has none.</param>
public sealed record CosemWork(
    Guid Id,
    Guid DeviceProfileId,
    string LogicalDeviceName,
    CosemOperation Operation,
    ushort ClassId,
    string Obis,
    byte Index,
    string? ValueXml,
    byte? AccessSelector = null,
    string? AccessXml = null,
    string? GatewayName = null,
    bool ValueIsProtected = false,
    string? Standard = null)
{
    /// <summary>Without the value: an opened one can be a secret.</summary>
    public override string ToString() => $"{Operation} of {ClassId} {Obis} {Index} for {LogicalDeviceName} ({Id})";
}
