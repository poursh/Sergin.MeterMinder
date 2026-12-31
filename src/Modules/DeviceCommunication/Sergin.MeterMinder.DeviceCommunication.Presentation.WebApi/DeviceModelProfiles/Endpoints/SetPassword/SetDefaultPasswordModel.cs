namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.SetPassword;

/// <summary>The default password: 1 to 32 printable ASCII characters.</summary>
public record SetDefaultPasswordModel(string Password)
{
    public override string ToString() => "SetDefaultPasswordModel { password hidden }";
}
