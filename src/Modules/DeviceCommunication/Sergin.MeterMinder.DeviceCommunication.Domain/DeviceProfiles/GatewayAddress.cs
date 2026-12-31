using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Domain.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

/// <summary>The network of a gateway a meter is on: one byte of the DLMS gateway prefix, 0 when the gateway has one network.</summary>
public sealed record GatewayNetworkId(byte Value) : IValueObject<byte>;

/// <summary>
/// A meter's address on its gateway's network, 1 to 32 bytes: what the DLMS gateway prefix carries after the network id. Equal
/// by value, and shown as upper-case hex. Not a secret.
/// </summary>
public sealed record GatewayPhysicalAddress : IValueObject<byte[]>
{
    public const int MaxLength = 32;

    public GatewayPhysicalAddress(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value.Length is 0 or > MaxLength)
        {
            throw new ArgumentException($"A physical address is 1 to {MaxLength} bytes.", nameof(value));
        }

        Value = [.. value];
    }

    public byte[] Value { get; }

    /// <summary>Reads an address as a person types it: hex digits in any case, two per byte, spaces ignored.</summary>
    public static ErrorOr<GatewayPhysicalAddress> FromHex(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);

        string digits = string.Concat(hex.Where(c => !char.IsWhiteSpace(c)));

        if (digits.Length is 0 or > MaxLength * 2 || digits.Length % 2 != 0 || !digits.All(char.IsAsciiHexDigit))
        {
            return Error.Validation(
                nameof(GatewayPhysicalAddress),
                "A physical address is 1 to 32 bytes, entered as pairs of hexadecimal digits.",
                ErrorText.Of(DeviceProfileErrorKeys.GatewayAddressFormat));
        }

        return new GatewayPhysicalAddress(Convert.FromHexString(digits));
    }

    public bool Equals(GatewayPhysicalAddress? other) => other is not null && Value.AsSpan().SequenceEqual(other.Value);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.AddBytes(Value);
        return hash.ToHashCode();
    }

    public override string ToString() => Convert.ToHexString(Value);
}
