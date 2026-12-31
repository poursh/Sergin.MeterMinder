namespace Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.SetKeys;

/// <summary>Each default key as 32 hex digits; a key left out or blank keeps the stored one.</summary>
public record SetDefaultKeysModel(string? EncryptionKeyHex, string? AuthenticationKeyHex, string? MasterKeyHex)
{
    public override string ToString() => "SetDefaultKeysModel { keys hidden }";
}
