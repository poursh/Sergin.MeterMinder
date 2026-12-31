namespace Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

/// <summary>
/// The one form a source time takes in the copy: truncated to whole microseconds, the precision Postgres keeps, and marked
/// UTC. Every stored and every compared time goes through it, so a time read back from the database compares equal to the
/// event's time it was written from.
/// </summary>
public static class SourceTime
{
    public static DateTime Of(DateTime utc)
        => DateTime.SpecifyKind(utc.AddTicks(-(utc.Ticks % 10)), DateTimeKind.Utc);
}
