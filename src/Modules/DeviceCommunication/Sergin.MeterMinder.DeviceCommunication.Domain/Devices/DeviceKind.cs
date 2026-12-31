namespace Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

/// <summary>What a device model's devices are, as DeviceManagement says. Chosen there when the model is added and never changed.</summary>
public enum DeviceKind
{
    Meter,
    Gateway,
}

/// <summary>The lower-case text a kind is published by DeviceManagement and stored here as.</summary>
public static class DeviceKindNames
{
    public const string Meter = "meter";
    public const string Gateway = "gateway";

    public static string ToName(this DeviceKind kind) => kind switch
    {
        DeviceKind.Meter => Meter,
        DeviceKind.Gateway => Gateway,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown device kind."),
    };

    /// <exception cref="ArgumentOutOfRangeException">The text names no kind; it is never read as a meter.</exception>
    public static DeviceKind Parse(string name) => name switch
    {
        Meter => DeviceKind.Meter,
        Gateway => DeviceKind.Gateway,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown device kind."),
    };
}
