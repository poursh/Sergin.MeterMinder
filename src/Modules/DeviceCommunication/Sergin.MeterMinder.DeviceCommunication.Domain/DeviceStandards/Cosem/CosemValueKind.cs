namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;

/// <summary>Where the value a catalog entry sends comes from.</summary>
public enum CosemValueKind
{
    /// <summary>The entry sends no value.</summary>
    None,

    /// <summary>The Connector's UTC time when it sends, with deviation 0.</summary>
    HesTimeNow,

    /// <summary>A clock date-time and deviation entered by the operator.</summary>
    ClockValue,

    /// <summary>The method parameter <c>integer 0</c>.</summary>
    ActionZero,

    /// <summary>A value of the attribute's data type, entered by the operator.</summary>
    TypedValue,

    /// <summary>A value the entry's shape describes, entered by the operator; nothing is entered for null-data.</summary>
    Shaped,
}
