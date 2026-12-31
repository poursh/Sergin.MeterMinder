using System.Security.Cryptography;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator.Meters;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Connector;

public class PushAuthenticationTests
{
    private static readonly MeterIdentity identity = new("SRG", 90, MeterType.SinglePhase, 7, 2026, 10000001);

    private static byte[] ConnectivityPush(byte[] authenticationKey)
    {
        var server = new SimulatedMeterServer(identity, MeterState.CreateNew(identity.Serial, 1000, TimeProvider.System), new MeterSecurity(authenticationKey, TestKeys.EncryptionKey, TestKeys.MasterKey), TimeProvider.System);
        return server.ConnectivityPushMessages().Single();
    }

    [Fact]
    public void AuthenticPush_IsOpened_WithItsSystemTitleAndCounter()
    {
        AuthenticPush push = PushAuthenticator.Open(ConnectivityPush(TestKeys.AuthenticationKey), TestKeys.EncryptionKey, TestKeys.AuthenticationKey);

        Assert.Equal(identity.SystemTitle, push.SystemTitle);
        Assert.Equal(0x0F, push.Apdu[0]); // data-notification
    }

    [Fact]
    public void PushWithAChangedByte_IsRefused()
    {
        byte[] frame = ConnectivityPush(TestKeys.AuthenticationKey);
        frame[^14] ^= 0x01;

        Assert.ThrowsAny<CryptographicException>(() => PushAuthenticator.Open(frame, TestKeys.EncryptionKey, TestKeys.AuthenticationKey));
    }

    [Fact]
    public void PushMadeWithAnotherAuthenticationKey_IsRefused()
        => Assert.ThrowsAny<CryptographicException>(() => PushAuthenticator.Open(ConnectivityPush(TestKeys.OtherKey), TestKeys.EncryptionKey, TestKeys.AuthenticationKey));
}
