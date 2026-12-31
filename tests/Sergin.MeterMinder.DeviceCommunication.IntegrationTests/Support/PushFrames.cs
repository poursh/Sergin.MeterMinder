using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

/// <summary>
/// Pushes the simulated meters cannot send, because their names and titles always follow FID2: any name under any system title,
/// ciphered with the test keys as a real meter would (suite 0, authenticated and encrypted).
/// </summary>
internal static class PushFrames
{
    private const int TagLength = 12;

    public static byte[] Connectivity(string logicalDeviceName, byte[] systemTitle, uint invocationCounter)
    {
        byte[] name = Encoding.ASCII.GetBytes(logicalDeviceName);

        // Data-Notification: invoke id, no date-time, then a structure of the name and the IP address, both octet-strings.
        byte[] plain = [0x0F, 0, 0, 0, 1, 0x00, 0x02, 0x02, 0x09, (byte)name.Length, .. name, 0x09, 0x04, 127, 0, 0, 1];

        byte[] counter = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(counter, invocationCounter);
        byte[] nonce = [.. systemTitle, .. counter];
        byte[] associatedData = [0x30, .. TestKeys.AuthenticationKey];
        byte[] cipherText = new byte[plain.Length];
        byte[] tag = new byte[TagLength];
        using (var gcm = new AesGcm(TestKeys.EncryptionKey, TagLength))
        {
            gcm.Encrypt(nonce, plain, cipherText, tag, associatedData);
        }

        byte[] apdu =
        [
            0xDB, (byte)systemTitle.Length, .. systemTitle,
            (byte)(1 + counter.Length + cipherText.Length + TagLength), 0x30, .. counter, .. cipherText, .. tag,
        ];

        // Wrapper: version 1, from logical device 1 to the pre-established client 102.
        return [0x00, 0x01, 0x00, 0x01, 0x00, 0x66, 0x00, (byte)apdu.Length, .. apdu];
    }
}
