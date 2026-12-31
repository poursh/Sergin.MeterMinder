using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>The COSEM commands page's header and catalog.</summary>
/// <param name="ProfileId">The device's live profile; null when the device has none.</param>
/// <param name="DeviceIdText">The device's id as DeviceManagement shows it.</param>
/// <param name="Standard">The profile's device standard (its model profile's, Generic without one); null without a profile.</param>
/// <param name="Status">The profile's stored status; null without a profile.</param>
/// <param name="PendingReason">Why a Pending profile is not Ready; null otherwise.</param>
/// <param name="LastReadAtUtc">When the Connector last read the meter; null when never, or without a profile.</param>
/// <param name="CatalogKeys">The keys of the catalog the standard has for the device's kind, in catalog order; empty without a profile or for Generic.</param>
/// <param name="Kind">The kind of the device's model.</param>
/// <param name="BehindGateway">The meter is registered under a gateway, so its requests go through that gateway.</param>
/// <param name="GatewayId">DeviceManagement's id of that gateway; null when there is none, or when the reader cannot see it.</param>
/// <param name="GatewayIdText">The gateway's id as DeviceManagement shows it; null whenever <paramref name="GatewayId"/> is.</param>
/// <param name="LogicalDeviceName">The profile's name, which a person types to confirm a strong command; null when it has none.</param>
public sealed record CosemPageResponse(
    DeviceProfileId? ProfileId,
    string DeviceIdText,
    DeviceStandardCode? Standard,
    DeviceProfileStatus? Status,
    DeviceProfilePendingReason? PendingReason,
    DateTime? LastReadAtUtc,
    IReadOnlyList<string> CatalogKeys,
    DeviceKind Kind = DeviceKind.Meter,
    bool BehindGateway = false,
    Guid? GatewayId = null,
    string? GatewayIdText = null,
    string? LogicalDeviceName = null);
