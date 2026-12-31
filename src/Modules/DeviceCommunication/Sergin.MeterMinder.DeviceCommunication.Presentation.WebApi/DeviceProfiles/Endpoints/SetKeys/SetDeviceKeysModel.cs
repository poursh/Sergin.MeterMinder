namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.SetKeys;

/// <summary>Each key as 32 hex digits; a key left out or blank keeps the stored one.</summary>
public record SetDeviceKeysModel(string? EncryptionKeyHex, string? AuthenticationKeyHex, string? MasterKeyHex)
{
    public override string ToString() => "SetDeviceKeysModel { keys hidden }";
}
