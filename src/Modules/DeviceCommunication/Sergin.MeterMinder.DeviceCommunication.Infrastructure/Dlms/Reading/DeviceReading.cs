namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>What the Connector read from a device. <paramref name="EnergyWh"/> is null for a gateway, which measures none.</summary>
public sealed record DeviceReading(string LogicalDeviceName, DateTimeOffset MeterClock, string SerialNumber, long? EnergyWh, DateTimeOffset ReadAtUtc);

/// <summary>A meter that was identified but could not be read, and where it failed.</summary>
public sealed record DeviceFailure(string LogicalDeviceName, string Step, string Error);
