using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Connector;

public class MeterSessionsTests
{
    private static readonly TimeSpan wait = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan notYet = TimeSpan.FromMilliseconds(500);

    [Fact]
    public async Task Second_session_waits_for_first()
    {
        var sessions = new MeterSessions();
        IAsyncDisposable first = await sessions.EnterAsync("meter-a", CancellationToken.None);

        Task<IAsyncDisposable> second = sessions.EnterAsync("meter-a", CancellationToken.None);

        await Task.Delay(notYet);
        Assert.False(second.IsCompleted);

        await first.DisposeAsync();
        IAsyncDisposable entered = await second.WaitAsync(wait);
        await entered.DisposeAsync();
    }

    [Fact]
    public async Task Different_meters_run_in_parallel()
    {
        var sessions = new MeterSessions();
        await using IAsyncDisposable first = await sessions.EnterAsync("meter-a", CancellationToken.None);

        await using IAsyncDisposable second = await sessions.EnterAsync("meter-b", CancellationToken.None).WaitAsync(wait);

        Assert.NotNull(second);
    }

    [Fact]
    public async Task Cancelled_wait_does_not_leak_the_slot()
    {
        var sessions = new MeterSessions();
        IAsyncDisposable first = await sessions.EnterAsync("meter-a", CancellationToken.None);
        using var cancel = new CancellationTokenSource();
        Task<IAsyncDisposable> waiting = sessions.EnterAsync("meter-a", cancel.Token);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);

        await first.DisposeAsync();

        await using IAsyncDisposable again = await sessions.EnterAsync("meter-a", CancellationToken.None).WaitAsync(wait);
        Assert.NotNull(again);
    }

    [Fact]
    public async Task Disposing_twice_releases_once()
    {
        var sessions = new MeterSessions();
        IAsyncDisposable first = await sessions.EnterAsync("meter-a", CancellationToken.None);
        await first.DisposeAsync();
        await first.DisposeAsync();

        await using IAsyncDisposable second = await sessions.EnterAsync("meter-a", CancellationToken.None);
        Task<IAsyncDisposable> third = sessions.EnterAsync("meter-a", CancellationToken.None);

        await Task.Delay(notYet);
        Assert.False(third.IsCompleted);
    }

    [Fact]
    public async Task First_contact_read_takes_the_lock()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        string name = ConnectorAndFleet.NameOf(10_000_001);
        IAsyncDisposable held = await system.MeterSessions.EnterAsync(name, CancellationToken.None);

        await system.AddFleetAsync(1);
        await system.WaitForAsync(online => online.ConnectedNames.Contains(name), wait);
        await Task.Delay(TimeSpan.FromSeconds(2));

        Assert.Empty(system.OnlineDevices.LastReadings);
        Assert.Empty(system.Profiles.Reads);

        await held.DisposeAsync();

        await system.WaitForAsync(online => online.LastReadings.Count == 1, wait);
        Assert.Single(system.Profiles.Reads);
    }
}
