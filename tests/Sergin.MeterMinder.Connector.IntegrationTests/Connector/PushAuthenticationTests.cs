using System.Security.Cryptography;
using Sergin.MeterMinder.Connector.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator.Meters;
using Sergin.MeterMinder.Hosts.Connector.Identification;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Connector;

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

    [Fact]
    public void SystemTitle_MustMatchTheLogicalDeviceName()
    {
        Assert.True(PushAuthenticator.TitleMatchesName(identity.SystemTitle, "SRG0010710000001"));
        Assert.False(PushAuthenticator.TitleMatchesName(identity.SystemTitle, "SRG0010710000002"));
        Assert.False(PushAuthenticator.TitleMatchesName(identity.SystemTitle, "FAR0010710000001"));
    }

    [Fact]
    public void PushCounters_RefuseACounterAlreadySeen()
    {
        var counters = new PushCounters();

        Assert.True(counters.TryAccept("SRG0010710000001", 5));
        Assert.False(counters.TryAccept("SRG0010710000001", 5));
        Assert.False(counters.TryAccept("SRG0010710000001", 4));
        Assert.True(counters.TryAccept("SRG0010710000001", 6));
        Assert.True(counters.TryAccept("SRG0010710000002", 1));
    }
}
