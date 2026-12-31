using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>What the COSEM commands page reads of a device's live profile.</summary>
/// <param name="Standard">The live model profile's standard; Generic without one.</param>
/// <param name="Kind">The kind of the device's model; Meter while the model's copy has not arrived.</param>
/// <param name="GatewayDeviceId">DeviceManagement's id of the gateway the meter is under, whether or not the reader may see it.</param>
public sealed record CosemProfileRow(
    Guid Id,
    DeviceStandardCode Standard,
    DeviceProfileStatus Status,
    DeviceProfilePendingReason? PendingReason,
    DateTime? LastReadAtUtc,
    DeviceKind Kind,
    Guid? GatewayDeviceId,
    string? LogicalDeviceName);
