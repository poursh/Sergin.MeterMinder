using Sergin.MeterMinder.Connector.Domain.DeviceStandards;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Cosem;

/// <summary>What the COSEM commands page reads of a device's live profile.</summary>
/// <param name="Standard">The live model profile's standard; Generic without one.</param>
public sealed record CosemProfileRow(
    Guid Id,
    DeviceStandardCode Standard,
    DeviceProfileStatus Status,
    DeviceProfilePendingReason? PendingReason,
    DateTime? LastReadAtUtc);
