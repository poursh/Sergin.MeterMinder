namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>A clock value the operator entered, sent as entered.</summary>
/// <param name="DateTime">The meter's local date and time, to the second.</param>
/// <param name="DeviationMinutes">
/// Minutes to add to the local time to get UTC (Blue Book sign: UTC+03:30 is -210), -720 to +840; null is "not specified".
/// </param>
public sealed record CosemClockValue(DateTime DateTime, short? DeviationMinutes);
