namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>
/// A page of a profile's stored COSEM requests, newest first, their count, the current one (or null), and the newest that
/// succeeded, failed or expired (or null).
/// </summary>
public sealed record CosemRequestPage(
    IReadOnlyList<CosemRequestRow> Items, int TotalCount, CosemRequestRow? Current, CosemRequestRow? LatestFinished);
