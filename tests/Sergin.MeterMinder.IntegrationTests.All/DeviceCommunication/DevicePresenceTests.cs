using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using ErrorOr;
using MediatR;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.HtmlRendering.Infrastructure;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetByDevice;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetPresence;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;
using Device = Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication.GatewayConnectionPanelTests.Device;
using World = Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication.GatewayConnectionPanelTests.World;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// Whether a device is connected: what the Connectors' renewals leave in <c>dc.device_presence</c>, what the queries make of it,
/// and the sign on the Connection panel. Every test has devices and Connector names of its own.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed partial class DevicePresenceTests(SerginWebApiFactory<Program> factory)
{
    private static readonly (DateTime Utc, long Timestamp) anchor = (DateTime.UtcNow, Stopwatch.GetTimestamp());
    private static readonly string[] signs = ["Connected", "Not connected", "Gateway connected", "Gateway not connected"];

    private readonly DeviceProfileCommandTests commands = new(factory);
    private readonly GatewayConnectionPanelTests devices = new(factory);
    private readonly DevicePresenceStore store = NewStore();
    private readonly string connector = $"connector-{Guid.CreateVersion7()}";
    private readonly string other = $"other-{Guid.CreateVersion7()}";

    [Fact]
    public async Task Renewed_device_is_connected()
    {
        Device meter = await DirectAsync();
        Assert.Null((await ReadAsync(meter)).ConnectedSinceUtc);
        DateTime since = DateTime.UtcNow.AddMinutes(-5);

        await RenewAsync(connector, meter, since);

        DeviceProfileQueryResponse read = await ReadAsync(meter);
        AssertAbout(since, read.ConnectedSinceUtc);
        Assert.Null(read.GatewayConnected);

        // The start does not move from one renewal to the next.
        await RenewAsync(connector, meter, since);
        Assert.Equal(read.ConnectedSinceUtc, (await PresenceAsync(meter)).ConnectedSinceUtc);
    }

    [Fact]
    public async Task Row_older_than_45_seconds_is_not_connected()
    {
        Device meter = await DirectAsync();
        await RenewAsync(connector, meter);

        await AgeAsync(meter, seconds: 40);
        Assert.NotNull((await ReadAsync(meter)).ConnectedSinceUtc);
        Assert.NotNull((await PresenceAsync(meter)).ConnectedSinceUtc);

        await AgeAsync(meter, seconds: 45);
        Assert.Null((await ReadAsync(meter)).ConnectedSinceUtc);
        Assert.Null((await PresenceAsync(meter)).ConnectedSinceUtc);
    }

    [Fact]
    public async Task Device_missing_from_a_renewal_is_not_connected()
    {
        World world = await devices.WorldAsync();
        Device stays = await devices.DeviceAsync(world, "stays", world.MeterModel);
        Device leaves = await devices.DeviceAsync(world, "leaves", world.MeterModel);
        DateTime since = DateTime.UtcNow.AddMinutes(-1);
        await store.RenewAsync(connector, [Open(stays.Profile, since), Open(leaves.Profile, since)], CancellationToken.None);
        Assert.NotNull((await ReadAsync(leaves)).ConnectedSinceUtc);

        await store.RenewAsync(connector, [Open(stays.Profile, since)], CancellationToken.None);

        Assert.NotNull((await ReadAsync(stays)).ConnectedSinceUtc);
        Assert.Null((await ReadAsync(leaves)).ConnectedSinceUtc);
        Assert.Null(await ConnectorOfAsync(leaves));
    }

    [Fact]
    public async Task Device_that_moved_to_another_connector_stays_connected()
    {
        Device meter = await DirectAsync();
        DateTime before = DateTime.UtcNow.AddMinutes(-10);
        DateTime now = DateTime.UtcNow.AddMinutes(-1);
        await RenewAsync(connector, meter, before);
        DevicePresenceStore second = NewStore();
        await second.RenewAsync(other, [Open(meter.Profile, now)], CancellationToken.None);

        // The old socket is dead and nobody noticed yet.
        await RenewAsync(connector, meter, before);
        Assert.Equal(other, await ConnectorOfAsync(meter));

        // Then it is noticed, or the old Connector stops.
        await store.RenewAsync(connector, [], CancellationToken.None);
        Assert.Equal(other, await ConnectorOfAsync(meter));
        AssertAbout(now, (await ReadAsync(meter)).ConnectedSinceUtc);
    }

    [Fact]
    public async Task Connection_that_lost_the_device_never_takes_it_back()
    {
        Device meter = await DirectAsync();
        DateTime before = DateTime.UtcNow.AddMinutes(-10);
        await RenewAsync(connector, meter, before);
        DevicePresenceStore second = NewStore();
        await second.RenewAsync(other, [Open(meter.Profile, DateTime.UtcNow.AddMinutes(-1))], CancellationToken.None);
        await RenewAsync(connector, meter, before);

        // The device hangs up at the new Connector; its dead socket at the old one is still open.
        await second.RenewAsync(other, [], CancellationToken.None);
        await RenewAsync(connector, meter, before);
        Assert.Null((await ReadAsync(meter)).ConnectedSinceUtc);

        // A new connection to the old Connector is another matter.
        await RenewAsync(connector, meter, DateTime.UtcNow);
        Assert.Equal(connector, await ConnectorOfAsync(meter));
    }

    // The delete locks its rows in no fixed order, so two Connectors can meet in a deadlock and Postgres cancels one of them.
    [Fact]
    public async Task Renewal_cancelled_by_a_deadlock_is_tried_again()
    {
        World world = await devices.WorldAsync();
        Device[] two = [await devices.DeviceAsync(world, "one", world.MeterModel), await devices.DeviceAsync(world, "two", world.MeterModel)];
        two = [.. two.OrderBy(device => device.Profile.ToString(), StringComparer.Ordinal)];
        ConnectedDevice[] both = [.. two.Select(device => Open(device.Profile, DateTime.UtcNow.AddMinutes(-1)))];
        await store.RenewAsync(connector, both, CancellationToken.None);
        await using var connection = new Npgsql.NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using Npgsql.NpgsqlTransaction transaction = await connection.BeginTransactionAsync();

        // This side never gives way, so the renewal is the one Postgres cancels.
        await Dapper.SqlMapper.ExecuteAsync(connection, "SET LOCAL deadlock_timeout = '60s';", transaction: transaction);
        const string touch = "UPDATE dc.device_presence SET connector = connector WHERE device_profile_id = @Profile;";
        await Dapper.SqlMapper.ExecuteAsync(connection, touch, new { two[1].Profile }, transaction);

        // It holds the first row now and waits for the second.
        Task renewal = store.RenewAsync(connector, both, CancellationToken.None);
        await using var watcher = new Npgsql.NpgsqlConnection(ConnectionString);
        while (!await Dapper.SqlMapper.QuerySingleAsync<bool>(
            watcher, "SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE @Process = ANY(pg_blocking_pids(pid)));", new { Process = connection.ProcessID }))
        {
            Assert.False(renewal.IsCompleted);
            await Task.Delay(20);
        }

        await Dapper.SqlMapper.ExecuteAsync(connection, touch, new { two[0].Profile }, transaction);
        await transaction.CommitAsync();
        await renewal.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.NotNull((await ReadAsync(two[0])).ConnectedSinceUtc);
        Assert.NotNull((await ReadAsync(two[1])).ConnectedSinceUtc);
    }

    [Fact]
    public async Task Renewal_does_not_change_the_profile_version()
    {
        Device meter = await DirectAsync();
        RowVersion before = await VersionAsync(meter);

        await RenewAsync(connector, meter);
        await store.RenewAsync(connector, [], CancellationToken.None);

        Assert.Equal(before, await VersionAsync(meter));
    }

    // A renewal still names a device whose profile was just retired: the socket is open.
    [Fact]
    public async Task Retired_profile_keeps_no_row_and_its_row_blocks_no_delete()
    {
        World world = await devices.WorldAsync();
        Device gateway = await devices.DeviceAsync(world, "gateway", world.GatewayModel);
        Device meter = await devices.MeterAsync(world, "meter", gateway);
        await RenewAsync(connector, gateway);
        Assert.True((await ReadAsync(meter)).GatewayConnected);

        await commands.ExecuteAsync(
            "UPDATE dc.device_profile SET deleted_at_utc = now(), deleted_by = created_by WHERE id = @profile;", ("profile", gateway.Profile));

        Assert.False((await ReadAsync(meter)).GatewayConnected);
        await RenewAsync(connector, gateway);
        Assert.Null(await ConnectorOfAsync(gateway));

        await RenewAsync(connector, meter);
        await commands.ExecuteAsync("DELETE FROM dc.device_profile WHERE id = @profile;", ("profile", meter.Profile));
    }

    [Fact]
    public async Task Meter_behind_a_gateway_shows_the_gateways_state()
    {
        World world = await devices.WorldAsync();
        Device gateway = await devices.DeviceAsync(world, "gateway", world.GatewayModel);
        Device meter = await devices.MeterAsync(world, "meter", gateway);

        // A socket the meter still has of its own says nothing: requests do not use it.
        await RenewAsync(connector, meter);
        Assert.Equal((null, false), StateOf(await ReadAsync(meter)));
        Assert.Equal(new DevicePresenceQueryResponse(gateway.Id, null, false), await PresenceAsync(meter));

        await RenewAsync(connector, gateway);

        Assert.Equal((null, true), StateOf(await ReadAsync(meter)));
        Assert.Equal(new DevicePresenceQueryResponse(gateway.Id, null, true), await PresenceAsync(meter));
        Assert.NotNull((await ReadAsync(gateway)).ConnectedSinceUtc);
        Assert.Null((await ReadAsync(gateway)).GatewayConnected);

        // Only the read by device tells the gateway's state.
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<DeviceProfileQueryResponse> byId = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendAsync(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(meter.Profile)));
        Assert.Null(byId.Value.GatewayConnected);
    }

    [Fact]
    public async Task Panel_shows_connected_and_not_connected()
    {
        World world = await devices.WorldAsync();
        Device gateway = await devices.DeviceAsync(world, "gateway", world.GatewayModel);
        Device meter = await devices.MeterAsync(world, "meter", gateway);
        Device direct = await devices.DeviceAsync(world, "direct", world.MeterModel);

        Assert.Equal("Not connected", SignOf(await PageAsync(direct)));
        Assert.Equal("Not connected", SignOf(await PageAsync(gateway)));
        Assert.Equal("Gateway not connected", SignOf(await PageAsync(meter)));

        DateTime since = DateTime.UtcNow.AddMinutes(-5);
        await store.RenewAsync(connector, [Open(gateway.Profile, since), Open(direct.Profile, since)], CancellationToken.None);

        string page = await PageAsync(direct);
        Assert.Equal("Connected", SignOf(page));
        Assert.Matches("since [^<]*[0-9]", page);
        Assert.Equal("Connected", SignOf(await PageAsync(gateway)));
        string behind = await PageAsync(meter);
        Assert.Equal("Gateway connected", SignOf(behind));
        Assert.DoesNotMatch("since [^<]*[0-9]", behind);
    }

    [Fact]
    public async Task Reader_who_may_not_see_the_gateway_gets_no_state_of_it()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        World world = await devices.WorldAsync();
        Device gateway = await devices.DeviceAsync(world, "gateway", world.GatewayModel, tree.South);
        Device meter = await devices.MeterAsync(world, "meter", gateway, tree.North);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission);
        await RenewAsync(connector, gateway);

        await using Circuit circuit = await Circuit.OpenAsync(factory.Services, meter.Id, caller, tree.North);

        Assert.Contains("Cannot be seen from here", await circuit.HtmlAsync(), StringComparison.Ordinal);
        Assert.Null(SignOf(await circuit.HtmlAsync()));
        await circuit.PollAsync();
        Assert.Null(SignOf(await circuit.HtmlAsync()));
        Assert.Null((await SendAsync(new GetDevicePresenceQueryCommand(meter.Id), caller, tree.North)).Value.GatewayConnected);
        Assert.Null((await SendAsync(new GetDeviceProfileByDeviceIdQueryCommand(meter.Id), caller, tree.North)).Value.GatewayConnected);
    }

    [Fact]
    public async Task Presence_needs_the_device_in_reach_and_the_read_right_on_its_scope()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        World world = await devices.WorldAsync();
        Device meter = await devices.DeviceAsync(world, "meter", world.MeterModel, tree.North);
        TestCaller elsewhere = await tree.CreateGrantedCallerAsync(tree.South, RbacScenario.Read, DeviceProfilePermissions.Read.Permission);
        TestCaller without = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        Guid role = await tree.CreateRoleAsync(
            tree.South, $"sign-{Guid.CreateVersion7():N}"[..20], inheritable: true, DeviceProfilePermissions.Read.Permission);
        Assert.False((await tree.AssignAsync(without.Id.Value, role, tree.South, includeSubtree: true)).IsError);

        Assert.Equal(ErrorType.NotFound, (await SendAsync(new GetDevicePresenceQueryCommand(meter.Id), elsewhere, tree.South)).FirstError.Type);
        Assert.Equal(ErrorType.Forbidden, (await SendAsync(new GetDevicePresenceQueryCommand(meter.Id), without, tree.North)).FirstError.Type);
    }

    [Fact]
    public async Task Poll_changes_the_sign_and_reads_nothing_else()
    {
        Device meter = await DirectAsync();
        await using Circuit circuit = await Circuit.OpenAsync(factory.Services, meter.Id);
        Assert.Equal("Not connected", SignOf(await circuit.HtmlAsync()));
        RowVersion? loaded = circuit.Panel.LoadedVersion;
        circuit.Dispatcher.Sent.Clear();

        await RenewAsync(connector, meter);
        await circuit.PollAsync();

        Assert.Equal("Connected", SignOf(await circuit.HtmlAsync()));
        Assert.Equal(loaded, circuit.Panel.LoadedVersion);
        Assert.Equal([nameof(GetDevicePresenceQueryCommand)], circuit.Dispatcher.Sent);

        await store.RenewAsync(connector, [], CancellationToken.None);
        await circuit.PollAsync();

        Assert.Equal("Not connected", SignOf(await circuit.HtmlAsync()));
    }

    [Fact]
    public async Task Failed_poll_keeps_the_last_state()
    {
        Device meter = await DirectAsync();
        await RenewAsync(connector, meter);
        await using Circuit circuit = await Circuit.OpenAsync(factory.Services, meter.Id);
        await store.RenewAsync(connector, [], CancellationToken.None);

        circuit.Dispatcher.Answer = () => Error.Unexpected();
        await circuit.PollAsync();
        Assert.Equal("Connected", SignOf(await circuit.HtmlAsync()));

        circuit.Dispatcher.Answer = () => throw new InvalidOperationException("The database is away.");
        await circuit.PollAsync();
        Assert.Equal("Connected", SignOf(await circuit.HtmlAsync()));

        circuit.Dispatcher.Answer = null;
        await circuit.PollAsync();
        Assert.Equal("Not connected", SignOf(await circuit.HtmlAsync()));
    }

    // Not a failure: the reader may no longer see it, or there is nothing left to see.
    [Fact]
    public async Task Refused_poll_clears_the_sign()
    {
        Device meter = await DirectAsync();
        await RenewAsync(connector, meter);
        await using Circuit circuit = await Circuit.OpenAsync(factory.Services, meter.Id);

        foreach (Error refusal in new[] { Error.Forbidden(), Error.NotFound() })
        {
            circuit.Dispatcher.Answer = null;
            await circuit.PollAsync();
            Assert.Equal("Connected", SignOf(await circuit.HtmlAsync()));

            circuit.Dispatcher.Answer = () => refusal;
            await circuit.PollAsync();
            Assert.Null(SignOf(await circuit.HtmlAsync()));
        }
    }

    // 15 seconds long: the panel's own timer makes the read, nothing here does.
    [Fact]
    public async Task Panel_polls_by_itself_once_it_is_shown()
    {
        Device meter = await DirectAsync();
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        OpenPageOf(scope.ServiceProvider, meter.Id);
        var dispatcher = new PresenceDispatcher(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>());
        await using var renderer = new InteractiveRenderer(
            new Services(scope.ServiceProvider, dispatcher), scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.ShowAsync(meter.Id);
        Assert.Empty(dispatcher.Devices);

        var waited = Stopwatch.StartNew();
        while (dispatcher.Devices.Count == 0 && waited.Elapsed < TimeSpan.FromSeconds(40))
        {
            await Task.Delay(100);
        }

        Assert.Equal([meter.Id], dispatcher.Devices);
        Assert.All(renderer.Failures, failure => Assert.Contains("JavaScript", failure.Message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Late_answer_for_another_device_is_dropped()
    {
        World world = await devices.WorldAsync();
        Device first = await devices.DeviceAsync(world, "first", world.MeterModel);
        Device second = await devices.DeviceAsync(world, "second", world.MeterModel);
        await RenewAsync(connector, first);
        await using Circuit circuit = await Circuit.OpenAsync(factory.Services, first.Id);
        TaskCompletionSource released = circuit.Dispatcher.HoldNext();
        Task polling = circuit.PollAsync();
        await circuit.Dispatcher.Held;

        await circuit.ShowAsync(second.Id);
        released.SetResult();
        await polling;

        Assert.Equal("Not connected", SignOf(await circuit.HtmlAsync()));
        circuit.Dispatcher.Sent.Clear();
        circuit.Dispatcher.Devices.Clear();
        await circuit.PollAsync();
        Assert.Equal([second.Id], circuit.Dispatcher.Devices);
    }

    [Fact]
    public async Task Late_answer_brings_no_sign_back_after_the_record_is_gone()
    {
        Device meter = await DirectAsync();
        await using Circuit circuit = await Circuit.OpenAsync(factory.Services, meter.Id);
        await RenewAsync(connector, meter);
        TaskCompletionSource released = circuit.Dispatcher.HoldNext();
        Task polling = circuit.PollAsync();
        await circuit.Dispatcher.Held;
        await commands.ExecuteAsync(
            "UPDATE dc.device_profile SET deleted_at_utc = now(), deleted_by = created_by WHERE id = @profile;", ("profile", meter.Profile));

        await circuit.ShowAsync(meter.Id, generation: 1);
        released.SetResult();
        await polling;

        Assert.Contains("Communication profile not opened yet", await circuit.HtmlAsync(), StringComparison.Ordinal);
        Assert.Null(SignOf(await circuit.HtmlAsync()));
    }

    [Fact]
    public async Task Poll_never_overlaps_itself_and_ends_with_the_panel()
    {
        Device meter = await DirectAsync();
        await using Circuit circuit = await Circuit.OpenAsync(factory.Services, meter.Id);
        TaskCompletionSource released = circuit.Dispatcher.HoldNext();
        circuit.Dispatcher.Sent.Clear();
        Task polling = circuit.PollEveryAsync(TimeSpan.FromMilliseconds(20));
        await circuit.Dispatcher.Held;

        // Many ticks pass while one answer is awaited.
        await Task.Delay(TimeSpan.FromMilliseconds(300));
        Assert.Single(circuit.Dispatcher.Sent);

        await circuit.DisposePanelAsync();
        released.SetResult();
        await polling.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Single(circuit.Dispatcher.Sent);
    }

    // It holds no meter's socket, so it has nothing to write; with a writer it would delete another process's rows at worst.
    [Fact]
    public void The_UI_host_runs_no_presence_writer() =>
        Assert.DoesNotContain(factory.Services.GetServices<IHostedService>(), service => service is DevicePresenceWriter);

    [GeneratedRegex("""data-presence="[^"]*"[^>]*>(.*?)</div>""", RegexOptions.Singleline)]
    private static partial Regex Sign { get; }

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tag { get; }

    /// <summary>The text of the panel's sign; null when it shows none.</summary>
    private static string? SignOf(string html)
    {
        if (Sign.Match(html) is not { Success: true } found)
        {
            return null;
        }

        string text = Tag.Replace(found.Groups[1].Value, string.Empty).Trim();
        Assert.Contains(text, signs);

        return text;
    }

    private static (DateTime? Since, bool? Gateway) StateOf(DeviceProfileQueryResponse profile) => (profile.ConnectedSinceUtc, profile.GatewayConnected);

    // The container's clock is not exactly this process's.
    private static void AssertAbout(DateTime expected, DateTime? actual) =>
        Assert.InRange(actual ?? default, expected.AddSeconds(-10), expected.AddSeconds(10));

    private static string ConnectionString => Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database")!;

    private static DevicePresenceStore NewStore() => new(ConnectionString);

    // The same start gives the same timestamp, as one connection keeps its own.
    private static ConnectedDevice Open(Guid profile, DateTime since) =>
        new(profile, anchor.Timestamp + (long)((since - anchor.Utc).TotalSeconds * Stopwatch.Frequency));

    private async Task<Device> DirectAsync()
    {
        World world = await devices.WorldAsync();

        return await devices.DeviceAsync(world, "meter", world.MeterModel);
    }

    private Task RenewAsync(string by, Device device, DateTime? since = null) =>
        store.RenewAsync(by, [Open(device.Profile, since ?? DateTime.UtcNow.AddMinutes(-1))], CancellationToken.None);

    private Task AgeAsync(Device device, int seconds) => commands.ExecuteAsync(
        $"UPDATE dc.device_presence SET last_seen_at_utc = now() - interval '{seconds} seconds' WHERE device_profile_id = @profile;",
        ("profile", device.Profile));

    private static async Task<string?> ConnectorOfAsync(Device device)
    {
        await using var connection = new Npgsql.NpgsqlConnection(ConnectionString);

        return await Dapper.SqlMapper.QuerySingleOrDefaultAsync<string>(
            connection, "SELECT connector FROM dc.device_presence WHERE device_profile_id = @Profile;", new { device.Profile });
    }

    private async Task<DeviceProfileQueryResponse> ReadAsync(Device device) =>
        (await SendAsync(new GetDeviceProfileByDeviceIdQueryCommand(device.Id))).Value;

    private async Task<DevicePresenceQueryResponse> PresenceAsync(Device device) =>
        (await SendAsync(new GetDevicePresenceQueryCommand(device.Id))).Value;

    private async Task<RowVersion> VersionAsync(Device device)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return (await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendVersionedAsync(new GetDeviceProfileByDeviceIdQueryCommand(device.Id))).Value.Version;
    }

    private async Task<ErrorOr<TResponse>> SendAsync<TResponse>(IRequest<ErrorOr<TResponse>> request, IUserContext? caller = null, Guid? scopeId = null)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        Act(scope.ServiceProvider, caller, scopeId);

        return await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendAsync(request);
    }

    private static void Act(IServiceProvider services, IUserContext? caller, Guid? scopeId)
    {
        if (caller is not null)
        {
            services.GetRequiredService<UserContextAccessor>().Current = caller;
        }

        if (scopeId is { } set)
        {
            services.GetRequiredService<IAuthorizationScopeContext>().Set(set);
        }
    }

    private static void OpenPageOf(IServiceProvider services, Guid device) =>
        ((IHostEnvironmentNavigationManager)services.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", $"http://localhost/dm/devices/{device}");

    private async Task<string> PageAsync(Device device)
    {
        using HttpClient client = factory.CreateClient();

        return WebUtility.HtmlDecode(await client.GetStringAsync(new Uri($"/dm/devices/{device.Id}", UriKind.Relative)));
    }

    /// <summary>
    /// The panel kept alive the way a circuit keeps it. The static renderer runs nothing after a render, so the panel's own timer
    /// never starts: a test polls.
    /// </summary>
    private sealed class Circuit : IAsyncDisposable
    {
        private readonly AsyncServiceScope scope;
        private readonly HtmlRenderer renderer;
        private HtmlRootComponent page;
        private PanelHost? host;

        private Circuit(AsyncServiceScope scope)
        {
            this.scope = scope;
            Dispatcher = new PresenceDispatcher(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>());
            renderer = new HtmlRenderer(new Services(scope.ServiceProvider, Dispatcher), scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        }

        public PresenceDispatcher Dispatcher { get; }

        public DeviceConnectionPanel Panel => host!.Panel!;

        public static async Task<Circuit> OpenAsync(IServiceProvider services, Guid device, IUserContext? caller = null, Guid? scopeId = null)
        {
            AsyncServiceScope scope = services.CreateAsyncScope();
            Act(scope.ServiceProvider, caller, scopeId);
            OpenPageOf(scope.ServiceProvider, device);
            var circuit = new Circuit(scope);
            circuit.page = await circuit.renderer.Dispatcher.InvokeAsync(() => circuit.renderer.RenderComponentAsync<PanelHost>(
                ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    [nameof(PanelHost.Device)] = device,
                    [nameof(PanelHost.Capture)] = (Action<PanelHost>)(instance => circuit.host = instance),
                })));

            return circuit;
        }

        public Task<string> HtmlAsync() => renderer.Dispatcher.InvokeAsync(() => WebUtility.HtmlDecode(page.ToHtmlString()));

        public Task PollAsync() => renderer.Dispatcher.InvokeAsync(Panel.RefreshPresenceAsync);

        public async Task PollEveryAsync(TimeSpan interval)
        {
            using var timer = new PeriodicTimer(interval);
            await renderer.Dispatcher.InvokeAsync(() => Panel.PollPresenceAsync(timer));
        }

        /// <summary>Opens another device on the same page, or reloads it with another generation.</summary>
        public Task ShowAsync(Guid device, int generation = 0) => renderer.Dispatcher.InvokeAsync(() => Panel.SetParametersAsync(ParameterView.FromDictionary(
            new Dictionary<string, object?> { [nameof(DeviceConnectionPanel.Context)] = new SerginDetailPanelContext(device, ParentId: null, generation) })));

        public Task DisposePanelAsync() => renderer.Dispatcher.InvokeAsync(Panel.Dispose);

        public async ValueTask DisposeAsync()
        {
            await renderer.DisposeAsync();
            await scope.DisposeAsync();
        }
    }

    /// <summary>Runs what the panel does after a render, as a circuit does and the static renderer does not.</summary>
    private sealed class InteractiveRenderer(IServiceProvider services, ILoggerFactory loggers) : StaticHtmlRenderer(services, loggers)
    {
        /// <summary>There is no browser, so each call to its scripts fails (its time zone, MudBlazor's popovers).</summary>
        public List<Exception> Failures { get; } = [];

        public Task ShowAsync(Guid device) => Dispatcher.InvokeAsync(() => BeginRenderingComponent(
            typeof(PanelHost),
            ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(PanelHost.Device)] = device,
                [nameof(PanelHost.Capture)] = (Action<PanelHost>)(_ => { }),
            })).QuiescenceTask);

#pragma warning disable BL0006 // the only way to say that a render was displayed; the batch itself is not read
        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;
#pragma warning restore BL0006

        protected override void HandleException(Exception exception) => Failures.Add(exception);
    }

    private sealed class Services(IServiceProvider inner, ISerginDispatcher dispatcher) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(ISerginDispatcher) ? dispatcher : inner.GetService(serviceType);
    }

    /// <summary>Remembers what the panel sends, and can hold the answer of one presence query or give another one.</summary>
    private sealed class PresenceDispatcher(ISerginDispatcher inner) : ISerginDispatcher
    {
        private readonly TaskCompletionSource held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource? hold;

        public List<string> Sent { get; } = [];

        public List<Guid> Devices { get; } = [];

        public Func<Error>? Answer { get; set; }

        public Task Held => held.Task.WaitAsync(TimeSpan.FromSeconds(30));

        public TaskCompletionSource HoldNext() => hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<ErrorOr<TResponse>> SendAsync<TResponse>(IRequest<ErrorOr<TResponse>> request, CancellationToken cancellationToken = default)
        {
            Sent.Add(request.GetType().Name);
            if (request is not GetDevicePresenceQueryCommand presence)
            {
                return await inner.SendAsync(request, cancellationToken);
            }

            Devices.Add(presence.DmDeviceId);
            if (Answer is not null)
            {
                return Answer();
            }

            ErrorOr<TResponse> answer = await inner.SendAsync(request, cancellationToken);
            if (hold is { } waiting)
            {
                hold = null;
                held.TrySetResult();
                await waiting.Task;
            }

            return answer;
        }

        public Task<ErrorOr<Versioned<TResponse>>> SendVersionedAsync<TResponse>(
            IRequest<ErrorOr<TResponse>> request, RowVersion? expected = null, CancellationToken cancellationToken = default)
        {
            Sent.Add(request.GetType().Name);

            return inner.SendVersionedAsync(request, expected, cancellationToken);
        }
    }

    private sealed class PanelHost : ComponentBase
    {
        [Parameter]
        public Guid Device { get; set; }

        [Parameter]
        public Action<PanelHost> Capture { get; set; } = default!;

        public DeviceConnectionPanel? Panel { get; private set; }

        protected override void OnInitialized() => Capture(this);

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<DeviceConnectionPanel>(1);
            builder.AddComponentParameter(2, nameof(DeviceConnectionPanel.Context), new SerginDetailPanelContext(Device, ParentId: null, Generation: 0));
            builder.AddComponentReferenceCapture(3, instance => Panel = (DeviceConnectionPanel)instance);
            builder.CloseComponent();
        }
    }
}
