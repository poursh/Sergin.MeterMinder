using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>The COSEM commands page's header and catalog.</summary>
/// <param name="ProfileId">The device's live profile; null when the device has none.</param>
/// <param name="DeviceIdText">The device's id as DeviceManagement shows it.</param>
/// <param name="Standard">The profile's device standard (its model profile's, Generic without one); null without a profile.</param>
/// <param name="Status">The profile's stored status; null without a profile.</param>
/// <param name="PendingReason">Why a Pending profile is not Ready; null otherwise.</param>
/// <param name="LastReadAtUtc">When the Connector last read the meter; null when never, or without a profile.</param>
/// <param name="CatalogKeys">The keys of the standard's catalog, in catalog order; empty without a profile or for Generic.</param>
public sealed record CosemPageResponse(
    DeviceProfileId? ProfileId,
    string DeviceIdText,
    DeviceStandardCode? Standard,
    DeviceProfileStatus? Status,
    DeviceProfilePendingReason? PendingReason,
    DateTime? LastReadAtUtc,
    IReadOnlyList<string> CatalogKeys);
