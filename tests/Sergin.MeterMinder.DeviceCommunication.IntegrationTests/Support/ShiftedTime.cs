namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

/// <summary>The system's time, except that its timestamps, which measure how long ago something was, can be moved ahead.</summary>
internal sealed class ShiftedTime : TimeProvider
{
    private long shift;

    public override long GetTimestamp() => System.GetTimestamp() + Interlocked.Read(ref shift);

    public void Advance(TimeSpan by) => Interlocked.Add(ref shift, (long)(by.TotalSeconds * TimestampFrequency));
}
