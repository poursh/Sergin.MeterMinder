namespace Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

/// <summary>What a model's devices are. Chosen when the model is added and never changed.</summary>
public enum DeviceKind
{
    Meter,
    Gateway,
}

/// <summary>The lower-case text a kind is stored and published as.</summary>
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

    public static DeviceKind Parse(string name) => name switch
    {
        Meter => DeviceKind.Meter,
        Gateway => DeviceKind.Gateway,
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown device kind."),
    };
}
