namespace Sergin.MeterMinder.Connector.Presentation.WebApi.MeterProfiles.Endpoints.SetKeys;

/// <summary>Each key as 32 hex digits; a key left out or blank keeps the stored one.</summary>
public record SetMeterKeysModel(string? EncryptionKeyHex, string? AuthenticationKeyHex, string? MasterKeyHex)
{
    public override string ToString() => "SetMeterKeysModel { keys hidden }";
}
