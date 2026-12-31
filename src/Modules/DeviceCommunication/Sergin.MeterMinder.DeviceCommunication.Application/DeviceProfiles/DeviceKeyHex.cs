namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles;

/// <summary>
/// A key as a person types it: 32 hex digits, blank meaning "keep the stored key". Shared by Set keys on a device profile and
/// Set default keys on a model profile, so both accept and read the same text.
/// </summary>
internal static class DeviceKeyHex
{
    public static bool IsKeyOrBlank(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return true;
        }

        string trimmed = hex.Trim();

        return trimmed.Length == DeviceKey.Length * 2 && trimmed.All(char.IsAsciiHexDigit);
    }

    /// <summary>The key, or null for a blank field; the validator has refused anything else.</summary>
    public static DeviceKey? KeyOf(string? hex) => string.IsNullOrWhiteSpace(hex) ? null : new DeviceKey(Convert.FromHexString(hex.Trim()));
}
