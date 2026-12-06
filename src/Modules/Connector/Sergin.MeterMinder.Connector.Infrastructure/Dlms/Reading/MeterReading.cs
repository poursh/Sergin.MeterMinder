namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>What the Connector read from a meter on first contact.</summary>
public sealed record MeterReading(string LogicalDeviceName, DateTimeOffset MeterClock, string SerialNumber, long EnergyWh, DateTimeOffset ReadAtUtc);

/// <summary>A meter that was identified but could not be read, and where it failed.</summary>
public sealed record MeterFailure(string LogicalDeviceName, string Step, string Error);
