namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Cosem;

/// <summary>A page of a profile's stored COSEM requests, newest first, their count, and the current one (or null).</summary>
public sealed record CosemRequestPage(IReadOnlyList<CosemRequestRow> Items, int TotalCount, CosemRequestRow? Current);
