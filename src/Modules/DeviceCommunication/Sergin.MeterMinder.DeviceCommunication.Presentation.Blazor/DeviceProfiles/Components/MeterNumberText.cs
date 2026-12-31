using System.Text;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>
/// A meter's address on a DCU that knows its meters by number: the address is the number's ASCII bytes. It is stored and sent
/// as hex, as every address is, and a person reads and types the number.
/// </summary>
internal static class MeterNumberText
{
    /// <summary>The address of a number as typed, spaces around it ignored; null when it is not 1 to 32 printable ASCII characters.</summary>
    public static string? ToHex(string? number) =>
        number?.Trim() is { Length: >= 1 and <= GatewayPhysicalAddress.MaxLength } trimmed && !trimmed.AsSpan().ContainsAnyExceptInRange(' ', '~')
            ? Convert.ToHexString(Encoding.ASCII.GetBytes(trimmed))
            : null;

    /// <summary>The number an address stands for; null when there is no address, or when typing its text would give other bytes.</summary>
    public static string? FromHex(string? hex)
    {
        if (hex is null)
        {
            return null;
        }

        string number = Encoding.ASCII.GetString(Convert.FromHexString(hex));

        return ToHex(number) == hex ? number : null;
    }
}
