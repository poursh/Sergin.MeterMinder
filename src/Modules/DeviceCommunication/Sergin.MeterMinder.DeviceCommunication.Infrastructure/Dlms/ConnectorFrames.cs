namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>Tells a meter's push from a reply on its connection.</summary>
public static class ConnectorFrames
{
    private const int PreEstablishedClient = 102;

    /// <summary>
    /// FID2 meters push to the pre-established client (wrapper port 102, §2.2); replies go to the client that asked.
    /// So a push that arrives while a request is in flight is never taken as its reply.
    /// </summary>
    public static bool IsPush(byte[] frame)
        => frame is { Length: >= 6 } && ((frame[4] << 8) | frame[5]) == PreEstablishedClient;
}
