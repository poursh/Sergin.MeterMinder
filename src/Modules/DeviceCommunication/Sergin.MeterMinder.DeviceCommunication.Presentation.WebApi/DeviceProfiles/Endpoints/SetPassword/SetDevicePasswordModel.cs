namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.SetPassword;

/// <summary>The password: 1 to 32 printable ASCII characters.</summary>
public record SetDevicePasswordModel(string Password)
{
    public override string ToString() => "SetDevicePasswordModel { password hidden }";
}
