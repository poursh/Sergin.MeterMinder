namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>A page of a profile's COSEM requests, newest first, with how many there are and the current one.</summary>
/// <param name="Items">The page's requests, newest first.</param>
/// <param name="TotalCount">How many requests the profile has.</param>
/// <param name="Current">The run's request when a run was named, else the newest; null when there is none (yet).</param>
/// <param name="LatestFinished">The newest request that succeeded, failed or expired: what the header's connection reads.</param>
public sealed record CosemRequestsResponse(
    IReadOnlyList<CosemRequestItem> Items, int TotalCount, CosemRequestItem? Current, CosemRequestItem? LatestFinished);
