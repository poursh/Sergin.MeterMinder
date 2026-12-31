using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Simulator;

public sealed class MeterStateTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("meter-state-").FullName;

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public void EnergyWhAt_GrowsWithLoadAndElapsedTime()
    {
        var start = new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero);
        var state = new MeterState { Serial = 1, StartEnergyWh = 0, StartedAt = start, LoadWatts = 1000 };

        Assert.Equal(1000, state.EnergyWhAt(start.AddHours(1)), 3);
    }

    [Fact]
    public void ClockAt_AppliesTheOffset()
    {
        var now = new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero);
        var state = new MeterState { ClockOffset = TimeSpan.FromSeconds(-90) };

        Assert.Equal(now.AddSeconds(-90), state.ClockAt(now));
    }

    [Fact]
    public void CreateNew_LoadIsWithinTenPercent_AndStableForASerial()
    {
        var first = MeterState.CreateNew(42, 1000, TimeProvider.System);
        var second = MeterState.CreateNew(42, 1000, TimeProvider.System);

        Assert.Equal(first.LoadWatts, second.LoadWatts);
        Assert.InRange(first.LoadWatts, 900, 1100);
    }

    [Fact]
    public void StateStore_RoundTripsCounters()
    {
        var store = new MeterStateStore(Path.Combine(directory, "state.json"));
        store.Save([
            new MeterState { Serial = 1, InvocationCounter = 17, ReceivedInvocationCounter = 5, InstallationPushSent = true },
            new MeterState { Serial = 2, InvocationCounter = 3 }]);

        IReadOnlyDictionary<uint, MeterState> loaded = store.Load();

        Assert.Equal(17u, loaded[1].InvocationCounter);
        Assert.Equal(5u, loaded[1].ReceivedInvocationCounter);
        Assert.True(loaded[1].InstallationPushSent);
        Assert.Equal(3u, loaded[2].InvocationCounter);
    }

    [Fact]
    public void Old_state_file_loads_with_defaults()
    {
        string path = Path.Combine(directory, "old.json");
        File.WriteAllText(path, """[{"Serial":7,"InvocationCounter":4,"ClockOffset":"00:00:00"}]""");

        MeterState loaded = new MeterStateStore(path).Load()[7];

        Assert.True(loaded.OutputState);
        Assert.Equal(1, loaded.ControlState);
        Assert.Equal((short)0, loaded.ClockDeviationMinutes);
        Assert.Equal(4u, loaded.InvocationCounter);
    }

    [Fact]
    public void StateStore_RoundTripsDisconnectAndClockDeviation()
    {
        var store = new MeterStateStore(Path.Combine(directory, "new.json"));
        store.Save([new MeterState { Serial = 1, OutputState = false, ControlState = 0, ClockDeviationMinutes = -210 }]);

        MeterState loaded = store.Load()[1];

        Assert.False(loaded.OutputState);
        Assert.Equal(0, loaded.ControlState);
        Assert.Equal((short)-210, loaded.ClockDeviationMinutes);
    }

    [Fact]
    public void StateStore_MissingFile_LoadsEmpty()
        => Assert.Empty(new MeterStateStore(Path.Combine(directory, "missing.json")).Load());
}
