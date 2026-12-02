using System.Buffers.Binary;

namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>Reads the invocation counter of a ciphered APDU inside a wrapper frame, without deciphering it.</summary>
internal static class CipheredFrame
{
    private const int WrapperHeaderLength = 8;
    private const byte FirstGlobalTag = 0xC8;
    private const byte LastDedicatedTag = 0xD7;
    private const byte GeneralGlobalCiphering = 0xDB;
    private const byte GeneralDedicatedCiphering = 0xDC;

    /// <summary>
    /// glo-/ded-xxx APDUs are tag, length, security control, invocation counter (4 bytes);
    /// general-glo-/ded-ciphering puts the sender's system title between the tag and the length.
    /// </summary>
    public static bool TryReadInvocationCounter(ReadOnlySpan<byte> frame, out uint invocationCounter)
    {
        invocationCounter = 0;
        int p = WrapperHeaderLength;
        if (frame.Length <= p)
        {
            return false;
        }

        byte tag = frame[p++];
        if (tag is GeneralGlobalCiphering or GeneralDedicatedCiphering)
        {
            p += 1 + frame[p];
        }
        else if (tag is < FirstGlobalTag or > LastDedicatedTag)
        {
            return false;
        }

        if (frame.Length <= p)
        {
            return false;
        }

        p += frame[p] < 0x80 ? 1 : 1 + (frame[p] & 0x7F);
        p++; // security control byte

        if (frame.Length < p + 4)
        {
            return false;
        }

        invocationCounter = BinaryPrimitives.ReadUInt32BigEndian(frame[p..]);
        return true;
    }
}
