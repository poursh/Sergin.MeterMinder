using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>A push whose authentication tag verified: who sent it, its invocation counter, and the plain APDU.</summary>
internal sealed record AuthenticPush(byte[] SystemTitle, uint InvocationCounter, byte[] Apdu);

/// <summary>
/// Opens a pushed general-glo-ciphering APDU (security suite 0, security control 0x30: authenticated and encrypted)
/// and verifies its GCM tag, which Sergin.Dlms' Gurux-based deciphering does not. Without this check, a push made
/// with the wrong authentication key, or a changed one, would identify a meter.
/// </summary>
internal static class PushAuthenticator
{
    private const int WrapperHeaderLength = 8;
    private const byte GeneralGlobalCiphering = 0xDB;
    private const byte AuthenticatedAndEncrypted = 0x30;
    private const int TagLength = 12;
    private const int SystemTitleLength = 8;

    /// <summary>
    /// The sender's system title, in clear in the general-glo-ciphering header: what a push's device profile is looked up by,
    /// before its keys are known. Nothing about the frame is verified yet.
    /// </summary>
    /// <exception cref="InvalidDataException">The frame is not a general-glo-ciphering APDU with an 8-byte system title.</exception>
    public static byte[] ReadSystemTitle(byte[] frame)
    {
        ArgumentNullException.ThrowIfNull(frame);

        ReadOnlySpan<byte> apdu = frame.AsSpan(Math.Min(WrapperHeaderLength, frame.Length));
        if (apdu.Length < 2 + SystemTitleLength || apdu[0] != GeneralGlobalCiphering || apdu[1] != SystemTitleLength)
        {
            throw new InvalidDataException("The push is not a general-glo-ciphering APDU with an 8-byte system title.");
        }

        return apdu.Slice(2, SystemTitleLength).ToArray();
    }

    /// <exception cref="InvalidDataException">The frame is not a general-glo-ciphering APDU with policy 3.</exception>
    /// <exception cref="CryptographicException">The tag does not verify: wrong keys or a changed frame.</exception>
    public static AuthenticPush Open(byte[] frame, byte[] encryptionKey, byte[] authenticationKey)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(authenticationKey);

        ReadOnlySpan<byte> apdu = frame.AsSpan(WrapperHeaderLength);
        if (apdu.Length < 2 || apdu[0] != GeneralGlobalCiphering || apdu[1] != SystemTitleLength)
        {
            throw new InvalidDataException("The push is not a general-glo-ciphering APDU with an 8-byte system title.");
        }

        byte[] systemTitle = apdu.Slice(2, SystemTitleLength).ToArray();
        int p = 2 + SystemTitleLength;
        int length = ReadLength(apdu, ref p);
        if (length < 1 + 4 + TagLength || p + length > apdu.Length)
        {
            throw new InvalidDataException("The ciphered push is truncated.");
        }

        byte securityControl = apdu[p];
        if (securityControl != AuthenticatedAndEncrypted)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Security control 0x{securityControl:X2} is not policy 3 (authenticated and encrypted) on suite 0."));
        }

        uint invocationCounter = BinaryPrimitives.ReadUInt32BigEndian(apdu[(p + 1)..]);
        ReadOnlySpan<byte> cipherText = apdu.Slice(p + 5, length - 5 - TagLength);
        ReadOnlySpan<byte> tag = apdu.Slice(p + length - TagLength, TagLength);

        byte[] nonce = [.. systemTitle, .. apdu.Slice(p + 1, 4)];
        byte[] associatedData = [securityControl, .. authenticationKey];
        byte[] plain = new byte[cipherText.Length];

        using var gcm = new AesGcm(encryptionKey, TagLength);
        gcm.Decrypt(nonce, cipherText, tag, plain, associatedData);

        return new AuthenticPush(systemTitle, invocationCounter, plain);
    }

    private static int ReadLength(ReadOnlySpan<byte> apdu, ref int p)
    {
        byte first = apdu[p++];
        if (first < 0x80)
        {
            return first;
        }

        int length = 0;
        for (int i = 0; i < (first & 0x7F); i++)
        {
            length = (length << 8) | apdu[p++];
        }

        return length;
    }
}
