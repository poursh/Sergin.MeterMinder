using System.Buffers.Binary;
using System.Text;

namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>
/// The frames a Goldcard DCU sends unasked, and the two answers it waits for, written from the bytes of the vendor document.
/// The Connector has its own code for them on purpose: one mistake must not hide in both.
/// </summary>
internal static class GoldcardMessages
{
    private const int WrapperHeaderLength = 8;
    private const byte LoginCode = 0x0A;
    private const byte HeartbeatCode = 0x0C;
    private const byte LoginAnswerCode = 0xAA;
    private const byte HeartbeatAnswerCode = 0xCC;
    private const byte PushCode = 0x0F;
    private const byte ConfirmationCode = 0x10;
    private const byte Reserved = 0x01;
    private const byte LoginFlag = 0x00;
    private const byte UnsignedInteger = 0x11;

    // A long-invoke-id-and-priority: the confirmed service class, with the block number as the invoke id.
    private const uint ConfirmedService = 0x4000_0000;
    private const uint MaxBlock = 0x00FF_FFFF;

    // The document's login declares 2 bytes less than it carries, and its heartbeat 1 byte less.
    private const int LoginShortage = 2;
    private const int HeartbeatShortage = 1;

    // "Reserved" in the document, so the receiver must not check it.
    private static readonly byte[] checksum = [0, 0];

    public static byte[] Login(string number, byte signal, bool shortLength)
        => Frame([LoginCode, Reserved, .. Text(number), LoginFlag, UnsignedInteger, signal, .. checksum], shortLength ? LoginShortage : 0);

    public static byte[] Heartbeat(string number, byte signal, bool shortLength)
        => Frame([HeartbeatCode, Reserved, .. Text(number), UnsignedInteger, signal, .. checksum], shortLength ? HeartbeatShortage : 0);

    /// <summary>The vendor's data notification: one reading of the meter with <paramref name="meterNumber"/>, always the same.</summary>
    public static byte[] Push(uint block, string meterNumber)
    {
        return Frame(
            [
                PushCode, .. InvokeId(block), 0x00,
                .. Convert.FromHexString("020209060100630100FF010102031400000000000001D8"),
                0x0A, .. Text(meterNumber),
                .. Convert.FromHexString("0205090C07E6080F01130F00FFFFC4001180120000060000000012093A"),
            ],
            shortage: 0);
    }

    /// <summary>Whether the frame answers the login of the DCU with <paramref name="number"/>.</summary>
    public static bool IsLoginAnswer(byte[] frame, string number) => IsAnswer(frame, LoginAnswerCode, number);

    /// <summary>Whether the frame answers a heartbeat of the DCU with <paramref name="number"/>.</summary>
    public static bool IsHeartbeatAnswer(byte[] frame, string number) => IsAnswer(frame, HeartbeatAnswerCode, number);

    /// <summary>Whether the frame answers a login or a heartbeat, of whichever DCU.</summary>
    public static bool IsAnyAnswer(byte[] frame)
        => frame.Length > WrapperHeaderLength && frame[WrapperHeaderLength] is LoginAnswerCode or HeartbeatAnswerCode;

    /// <summary>Whether the frame looks like a confirmation of a push: any with the confirmation's code, or a push sent back.</summary>
    public static bool IsAnyConfirmation(byte[] frame)
        => frame.Length > WrapperHeaderLength && frame[WrapperHeaderLength] is ConfirmationCode or PushCode;

    /// <summary>Whether the frame is exactly the vendor's confirmation of the push of <paramref name="block"/>.</summary>
    public static bool IsConfirmationOf(byte[] frame, uint block)
        => frame.AsSpan(WrapperHeaderLength).SequenceEqual((byte[])[ConfirmationCode, .. InvokeId(block), 0x00]);

    private static byte[] InvokeId(uint block)
    {
        byte[] invokeId = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(invokeId, ConfirmedService | (block & MaxBlock));
        return invokeId;
    }

    // The second byte is not looked at: the document gives it two values.
    private static bool IsAnswer(byte[] frame, byte code, string number)
        => frame.Length > WrapperHeaderLength + 2
            && frame[WrapperHeaderLength] == code
            && frame.AsSpan(WrapperHeaderLength + 2).StartsWith(Text(number));

    /// <summary>The length in one byte, then the text.</summary>
    private static byte[] Text(string text) => [(byte)text.Length, .. Encoding.ASCII.GetBytes(text)];

    /// <summary>A wrapper frame from 1 to 1 whose header declares <paramref name="shortage"/> bytes less than it carries.</summary>
    private static byte[] Frame(byte[] apdu, int shortage)
    {
        int declared = apdu.Length - shortage;
        return [0, 1, 0, 1, 0, 1, (byte)(declared >> 8), (byte)declared, .. apdu];
    }
}
