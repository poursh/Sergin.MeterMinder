using System.Text;

namespace Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;

/// <summary>What a Goldcard DCU sends without being asked.</summary>
internal enum GoldcardFrameKind
{
    Login,
    Heartbeat,
    Push,
}

/// <summary>
/// The frames of a Goldcard DCU that are no DLMS answers, after the vendor document "Data Concentrator API with HES" V1.21: its
/// login, its heartbeat and its push, and the answers to the first two. A login is code, reserved byte, number length, number,
/// a flag, <c>11</c>, signal, checksum (2 bytes); a heartbeat is the same without the flag. Their header may declare fewer bytes
/// than they carry, so whatever follows the number may be missing. The checksum is reserved and not looked at.
/// </summary>
internal static class GoldcardFrames
{
    private const int CodeIndex = 8;
    private const int LengthIndex = CodeIndex + 2;
    private const int NumberIndex = LengthIndex + 1;
    private const int MaxNumberLength = 16;
    private const byte LoginCode = 0x0A;
    private const byte HeartbeatCode = 0x0C;
    private const byte PushCode = 0x0F;
    private const byte UnsignedInteger = 0x11;

    /// <summary>Whether the DCU sent this on its own, so that it is never taken for the answer to a request.</summary>
    public static bool IsUnsolicited(byte[] frame)
        => frame is { Length: > CodeIndex } && frame[CodeIndex] is LoginCode or HeartbeatCode or PushCode;

    /// <summary>
    /// False for any other frame, and for a login or heartbeat whose number is not 1 to 16 printable ASCII characters or does not
    /// fit in the frame.
    /// </summary>
    /// <param name="number">The DCU number; empty for a push, whose content is not read.</param>
    /// <param name="signal">The signal strength, 0 to 31; null for a push, and when the frame ends before it.</param>
    public static bool TryRead(byte[] frame, out GoldcardFrameKind kind, out string number, out byte? signal)
    {
        kind = default;
        number = string.Empty;
        signal = null;

        if (!IsUnsolicited(frame))
        {
            return false;
        }

        if (frame[CodeIndex] == PushCode)
        {
            kind = GoldcardFrameKind.Push;
            return true;
        }

        kind = frame[CodeIndex] == LoginCode ? GoldcardFrameKind.Login : GoldcardFrameKind.Heartbeat;
        if (frame.Length <= NumberIndex || frame[LengthIndex] is not (> 0 and <= MaxNumberLength) || frame.Length < NumberIndex + frame[LengthIndex])
        {
            return false;
        }

        ReadOnlySpan<byte> text = frame.AsSpan(NumberIndex, frame[LengthIndex]);
        if (text.ContainsAnyExceptInRange((byte)' ', (byte)'~'))
        {
            return false;
        }

        number = Encoding.ASCII.GetString(text);

        ReadOnlySpan<byte> rest = frame.AsSpan(NumberIndex + text.Length);
        if (kind == GoldcardFrameKind.Login && !rest.IsEmpty)
        {
            rest = rest[1..];
        }

        signal = rest is [UnsignedInteger, var value, ..] ? value : null;
        return true;
    }

    // The bytes of the vendor's examples: their second byte is 03 where the table says 01, and the DCU ignores it.
    public static byte[] LoginAnswer(string number) => Frame([0xAA, 0x03, (byte)number.Length, .. Encoding.ASCII.GetBytes(number), 0x00, 0x00, 0x00]);

    public static byte[] HeartbeatAnswer(string number) => Frame([0xCC, 0x03, (byte)number.Length, .. Encoding.ASCII.GetBytes(number), 0x00, 0x00]);

    /// <summary>A wrapper frame from 1 to 1 that declares what it carries.</summary>
    private static byte[] Frame(byte[] apdu) => [0x00, 0x01, 0x00, 0x01, 0x00, 0x01, 0x00, (byte)apdu.Length, .. apdu];
}
