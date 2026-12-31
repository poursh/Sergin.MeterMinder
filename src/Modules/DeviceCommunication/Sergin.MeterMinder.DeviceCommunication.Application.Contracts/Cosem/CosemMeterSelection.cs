namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

/// <summary>The rows of one meter to read from what a gateway stores for its meters.</summary>
/// <param name="MeterNumber">The meter's number, ASCII.</param>
/// <param name="From">The first time, on the gateway's own clock: it is sent as given, never converted.</param>
/// <param name="To">The last time, on the same clock.</param>
public sealed record CosemMeterSelection(string MeterNumber, DateTime From, DateTime To);
