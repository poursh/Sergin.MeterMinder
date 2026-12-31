namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

/// <summary>The FID2 interoperability test keys (Package 1 §17.2). Test values only.</summary>
internal static class TestKeys
{
    public const string AuthenticationKeyHex = "D0D1D2D3D4D5D6D7D8D9DADBDCDDDEDF";
    public const string EncryptionKeyHex = "000102030405060708090A0B0C0D0E0F";
    public const string MasterKeyHex = "00112233445566778899AABBCCDDEEFF";
    public const string OtherKeyHex = "F0F1F2F3F4F5F6F7F8F9FAFBFCFDFEFF";

    /// <summary>Sergin.Dlms takes the HES system title as eight ASCII characters.</summary>
    public const string HesSystemTitle = "SRGHES01";

    public static byte[] AuthenticationKey => Convert.FromHexString(AuthenticationKeyHex);
    public static byte[] EncryptionKey => Convert.FromHexString(EncryptionKeyHex);
    public static byte[] MasterKey => Convert.FromHexString(MasterKeyHex);
    public static byte[] OtherKey => Convert.FromHexString(OtherKeyHex);
}
