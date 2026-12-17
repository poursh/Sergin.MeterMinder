namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts;

/// <summary>
/// The keys DeviceManagement declares its detail views under. Other modules add their panels to a view by these keys, so
/// each key names one view for the life of the application.
/// </summary>
public static class DeviceManagementPanelKeys
{
    /// <summary>The device detail view.</summary>
    public const string Device = "dm.device";

    /// <summary>The device model detail view, a child of its manufacturer.</summary>
    public const string DeviceModel = "dm.device-model";
}
