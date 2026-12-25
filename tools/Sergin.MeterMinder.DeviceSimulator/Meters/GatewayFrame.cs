namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>
/// The prefix of the DLMS gateway protocol (Green Book 10.10) inside a wrapper frame: header (<c>E6</c> request, <c>E7</c>
/// response), network id, address length, address, then the APDU as the meter sees it.
/// </summary>
internal static class GatewayFrame
{
    private const int WrapperHeaderLength = 8;
    private const byte RequestHeader = 0xE6;
    private const byte ResponseHeader = 0xE7;

    // Header, network id and address length.
    private const int FixedPrefixLength = 3;

    /// <summary>Whether the frame is for a meter behind the gateway. Its prefix may still be malformed.</summary>
    public static bool IsForMeter(byte[] frame) => frame.Length > WrapperHeaderLength && frame[WrapperHeaderLength] == RequestHeader;

    /// <summary>
    /// Takes the request prefix off. <paramref name="inner"/> is a wrapper frame with the same client and server and no prefix.
    /// False for a frame without the prefix, and for a prefix that is cut short, has no address or has no APDU after it.
    /// </summary>
    public static bool TryUnwrap(byte[] frame, out byte networkId, out byte[] address, out byte[] inner)
    {
        networkId = 0;
        address = [];
        inner = [];

        if (!IsForMeter(frame) || frame.Length < WrapperHeaderLength + FixedPrefixLength)
        {
            return false;
        }

        ReadOnlySpan<byte> apdu = frame.AsSpan(WrapperHeaderLength);
        int addressLength = apdu[2];
        if (addressLength == 0 || apdu.Length <= FixedPrefixLength + addressLength)
        {
            return false;
        }

        networkId = apdu[1];
        address = apdu.Slice(FixedPrefixLength, addressLength).ToArray();
        inner = WithApdu(frame, apdu[(FixedPrefixLength + addressLength)..]);
        return true;
    }

    /// <summary>Puts the response prefix in front of the APDU of a meter's own wrapper frame.</summary>
    public static byte[] WrapResponse(byte[] innerFrame, byte networkId, byte[] address)
        => WithApdu(innerFrame, [ResponseHeader, networkId, (byte)address.Length, .. address, .. innerFrame.AsSpan(WrapperHeaderLength)]);

    /// <summary>A frame with the version, source and destination of <paramref name="frame"/>, and another APDU.</summary>
    private static byte[] WithApdu(byte[] frame, ReadOnlySpan<byte> apdu)
        => [.. frame.AsSpan(0, WrapperHeaderLength - 2), (byte)(apdu.Length >> 8), (byte)apdu.Length, .. apdu];
}
