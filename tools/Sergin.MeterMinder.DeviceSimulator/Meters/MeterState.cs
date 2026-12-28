namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>
/// What a simulated meter remembers. Saved to the state file so frame counters keep increasing across restarts.
/// </summary>
public sealed class MeterState
{
    public uint Serial { get; set; }
    public double StartEnergyWh { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public double LoadWatts { get; set; }
    public TimeSpan ClockOffset { get; set; }

    /// <summary>The meter's own outgoing invocation counter.</summary>
    public uint InvocationCounter { get; set; }

    /// <summary>The highest invocation counter the meter has accepted from the HES.</summary>
    public uint ReceivedInvocationCounter { get; set; }

    public bool InstallationPushSent { get; set; }

    /// <summary>The disconnect control's output state: true when the supply is connected.</summary>
    public bool OutputState { get; set; } = true;

    /// <summary>The disconnect control's control state: 0 disconnected, 1 connected, 2 ready for reconnection.</summary>
    public byte ControlState { get; set; } = 1;

    /// <summary>
    /// The deviation the clock was last set with, in minutes (Blue Book sign: UTC = local + deviation). Null is
    /// not specified (0x8000). A meter whose clock was never set reports 0.
    /// </summary>
    public short? ClockDeviationMinutes { get; set; } = 0;

    /// <summary>The clock's time_zone attribute in minutes from UTC (Blue Book sign), as last written; 0 until then.</summary>
    public short ClockTimeZoneMinutes { get; set; }

    /// <summary>Energy is computed from elapsed time, so a meter does no work between reads.</summary>
    public double EnergyWhAt(DateTimeOffset now) => StartEnergyWh + LoadWatts * (now - StartedAt).TotalHours;

    public DateTimeOffset ClockAt(DateTimeOffset now) => now + ClockOffset;

    /// <summary>A new meter whose load is a seeded ±10% around <paramref name="loadWatts"/>, stable for a serial.</summary>
    public static MeterState CreateNew(uint serial, double loadWatts, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);

#pragma warning disable CA5394, S2245 // simulated load, not security: a seeded generator keeps a meter's load stable
        double variation = new Random(unchecked((int)serial)).NextDouble();
#pragma warning restore CA5394, S2245

        return new MeterState
        {
            Serial = serial,
            StartedAt = time.GetUtcNow(),
            LoadWatts = loadWatts * (0.9 + 0.2 * variation),
        };
    }
}
