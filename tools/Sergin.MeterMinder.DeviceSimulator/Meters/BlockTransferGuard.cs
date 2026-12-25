using System.Security.Cryptography;

namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>
/// Tells a request for the next block that carries another invoke id than the Get it goes on with. A strict meter does not
/// answer one; the Gurux server under the simulator does. Follows the frames of one association. <paramref name="security"/> is null
/// for a device that never ciphers.
/// </summary>
internal sealed class BlockTransferGuard(MeterSecurity? security)
{
    private const int WrapperHeaderLength = 8;
    private const int CounterLength = 4;
    private const int TagLength = 12;
    private const byte AssociationRequest = 0x60;
    private const byte GetRequest = 0xC0;
    private const byte CipheredGetRequest = 0xC8;
    private const byte NextBlock = 2;

    // calling-AP-title [6], an octet string of 8 bytes: the client's system title.
    private static readonly byte[] callingTitle = [0xA6, 0x0A, 0x04, 0x08];

    private byte[]? clientTitle;
    private byte invokeId;

    public bool IsForeignNextBlock(ReadOnlySpan<byte> frame)
    {
        if (frame.Length <= WrapperHeaderLength)
        {
            return false;
        }

        ReadOnlySpan<byte> apdu = frame[WrapperHeaderLength..];
        if (apdu[0] == AssociationRequest)
        {
            int title = apdu.IndexOf(callingTitle);
            clientTitle = title < 0 ? null : apdu.Slice(title + callingTitle.Length, 8).ToArray();
            return false;
        }

        byte[]? get = apdu[0] switch
        {
            GetRequest => apdu.ToArray(),
            CipheredGetRequest => Decipher(apdu),
            _ => null,
        };

        // Get-request, its kind, invoke id and priority.
        if (get is not [GetRequest, var kind, var id, ..])
        {
            return false;
        }

        if (kind == NextBlock)
        {
            return id != invokeId;
        }

        invokeId = id;
        return false;
    }

    /// <summary>The plain APDU, or null when it cannot be deciphered: the server under the simulator refuses that one itself.</summary>
    private byte[]? Decipher(ReadOnlySpan<byte> apdu)
    {
        int start = 1 + (apdu[1] < 0x80 ? 1 : 1 + (apdu[1] & 0x7F));
        int text = start + 1 + CounterLength;
        if (security is null || clientTitle is null || apdu.Length < text + TagLength)
        {
            return null;
        }

        byte[] plain = new byte[apdu.Length - text - TagLength];
        using var cipher = new AesGcm(security.EncryptionKey, TagLength);
        try
        {
            cipher.Decrypt(
                [.. clientTitle, .. apdu.Slice(start + 1, CounterLength)],
                apdu.Slice(text, plain.Length),
                apdu[^TagLength..],
                plain,
                [apdu[start], .. security.AuthenticationKey]);
            return plain;
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }
    }
}
