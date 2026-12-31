using System.Text.RegularExpressions;
using ErrorOr;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.IntegrationTests;
using System.Diagnostics;
using Device = Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication.GatewayConnectionPanelTests.Device;
using World = Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication.GatewayConnectionPanelTests.World;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The connection in the COSEM page's header: the live sign of the device page's Connection panel, read again every 15 seconds,
/// and never at the cost of the page or of what the person types.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed partial class CosemPageSignTests(SerginWebApiFactory<Program> factory)
{
    private const string Buffer = "1-0:99.1.0.255";
    private const string ByDate = Buffer + ":a2:by-date";

    private static readonly string[] signs = ["Connected", "Not connected", "Gateway connected", "Gateway not connected"];

    private readonly GatewayConnectionPanelTests devices = new(factory);
    private readonly CosemCommandValidationTests profiles = new(factory);
    private readonly DevicePresenceStore store = new(Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database")!);
    private readonly string connector = $"connector-{Guid.CreateVersion7()}";

    [Fact]
    public async Task Header_shows_the_same_sign_as_the_device_page()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        World world = await devices.WorldAsync();
        Device gateway = await devices.DeviceAsync(world, "gateway", world.GatewayModel, tree.North);
        Device meter = await devices.MeterAsync(world, "meter", gateway, tree.North);
        Device direct = await devices.DeviceAsync(world, "direct", world.MeterModel, tree.North);

        Assert.Equal("Not connected", await OpenedSignAsync(tree, direct.Id));
        Assert.Equal("Not connected", await OpenedSignAsync(tree, gateway.Id));
        Assert.Equal("Gateway not connected", await OpenedSignAsync(tree, meter.Id));

        await RenewAsync(gateway.Profile, direct.Profile);

        Assert.Equal("Connected", await OpenedSignAsync(tree, direct.Id));
        Assert.Equal("Connected", await OpenedSignAsync(tree, gateway.Id));
        Assert.Equal("Gateway connected", await OpenedSignAsync(tree, meter.Id));
    }

    [Fact]
    public async Task Reader_who_may_not_see_the_gateway_gets_no_sign()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        World world = await devices.WorldAsync();
        Device gateway = await devices.DeviceAsync(world, "gateway", world.GatewayModel, tree.South);
        Device meter = await devices.MeterAsync(world, "meter", gateway, tree.North);
        await RenewAsync(gateway.Profile);

        await using LiveCosemPage page = await OpenAsync(tree, meter.Id);
        await page.RefreshPresenceAsync();

        Assert.Contains("Cannot be seen from here", await page.HtmlAsync(), StringComparison.Ordinal);
        Assert.Null(SignOf(await page.HtmlAsync()));
    }

    // The page needs cosem-read, the presence query the profile's read right.
    [Fact]
    public async Task Reader_without_the_profile_read_right_gets_the_page_without_a_sign()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        await RenewAsync(profile);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);

        await using LiveCosemPage page = await LiveCosemPage.OpenAsync(factory.Services, device, caller, tree.North, null);
        await page.RefreshPresenceAsync();

        string html = await page.HtmlAsync();
        Assert.Null(SignOf(html));
        Assert.Contains("Active energy import", html, StringComparison.Ordinal);
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task Presence_read_that_fails_does_not_fail_the_page_and_keeps_the_last_sign()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        await using LiveCosemPage page = await OpenAsync(tree, device);
        await RenewAsync(profile);
        await page.RefreshPresenceAsync();
        Assert.Equal("Connected", SignOf(await page.HtmlAsync()));

        foreach (Func<Error> failure in new Func<Error>[] { () => Error.Unexpected(), () => throw new InvalidOperationException("The database is away.") })
        {
            page.Dispatcher.PresenceAnswer = failure;
            await page.RefreshPresenceAsync();
            Assert.Equal("Connected", SignOf(await page.HtmlAsync()));
            await page.ReloadAsync();
            Assert.Equal("Connected", SignOf(await page.HtmlAsync()));
        }

        foreach (Error refusal in new[] { Error.Forbidden(), Error.NotFound() })
        {
            page.Dispatcher.PresenceAnswer = null;
            await page.RefreshPresenceAsync();
            Assert.Equal("Connected", SignOf(await page.HtmlAsync()));

            page.Dispatcher.PresenceAnswer = () => refusal;
            await page.RefreshPresenceAsync();
            Assert.Null(SignOf(await page.HtmlAsync()));
        }

        Assert.Contains("Active energy import", await page.HtmlAsync(), StringComparison.Ordinal);
        Assert.Empty(page.Errors);
    }

    // No request is unfinished, so the page's other poll reads nothing.
    [Fact]
    public async Task Changed_sign_leaves_an_open_editor_and_its_typed_values()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        await RenewAsync(profile);
        await using LiveCosemPage page = await OpenAsync(tree, device, Buffer);
        Assert.Equal("Connected", SignOf(await page.HtmlAsync()));
        await page.ClickAsync(ByDate);
        await page.TypeAsync("from", "2026-12-14 01:23");

        await store.RenewAsync(connector, [], CancellationToken.None);
        await page.RefreshPresenceAsync();

        string html = await page.HtmlAsync();
        Assert.Equal("Not connected", SignOf(html));
        Assert.Contains("value=\"2026-12-14 01:23\"", html, StringComparison.Ordinal);
        Assert.Contains($"data-command=\"{ByDate}:send\"", html, StringComparison.Ordinal);
        Assert.Empty(page.Errors);
    }

    // 15 seconds long: the page's own timer makes the read, nothing here does.
    [Fact]
    public async Task Page_reads_the_sign_again_by_itself()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        await RenewAsync(profile);
        await using LiveCosemPage page = await OpenAsync(tree, device);
        Assert.Equal("Connected", SignOf(await page.HtmlAsync()));
        await store.RenewAsync(connector, [], CancellationToken.None);

        var waited = Stopwatch.StartNew();
        while (SignOf(await page.HtmlAsync()) != "Not connected")
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(40), "The sign never changed.");
            await Task.Delay(100);
        }

        Assert.Equal([device, device], page.Dispatcher.PresenceReads);
        Assert.Empty(page.Errors);
    }

    [Fact]
    public async Task Late_answer_for_another_device_is_dropped()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid firstProfile, Guid first) = await profiles.ReadyProfileAsync(tree.Feeder1);
        (_, Guid second) = await profiles.ReadyProfileAsync(tree.Feeder1);
        await RenewAsync(firstProfile);
        await using LiveCosemPage page = await OpenAsync(tree, first);
        TaskCompletionSource released = page.Dispatcher.HoldNextPresence();
        Task polling = page.RefreshPresenceAsync();
        await page.Dispatcher.PresenceHeld;

        await page.SwitchDeviceAsync(second);
        Assert.Equal("Not connected", SignOf(await page.HtmlAsync()));
        released.SetResult();
        await polling;

        Assert.Equal("Not connected", SignOf(await page.HtmlAsync()));
        page.Dispatcher.PresenceReads.Clear();
        await page.RefreshPresenceAsync();
        Assert.Equal([second], page.Dispatcher.PresenceReads);
    }

    [Fact]
    public async Task Poll_never_overlaps_itself_and_ends_with_the_page()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        await using LiveCosemPage page = await OpenAsync(tree, device);
        TaskCompletionSource released = page.Dispatcher.HoldNextPresence();
        page.Dispatcher.PresenceReads.Clear();
        Task polling = page.PollPresenceEveryAsync(TimeSpan.FromMilliseconds(20));
        await page.Dispatcher.PresenceHeld;

        // Many ticks pass while one answer is awaited.
        await Task.Delay(TimeSpan.FromMilliseconds(300));
        Assert.Single(page.Dispatcher.PresenceReads);

        await page.DisposePageAsync();
        released.SetResult();
        await polling.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Single(page.Dispatcher.PresenceReads);
    }

    [GeneratedRegex(""">\s*Connection\s*</\w+>\s*<\w+[^>]*>([^<]*)<""")]
    private static partial Regex Sign { get; }

    /// <summary>The value of the header's Connection field; null when it shows none.</summary>
    private static string? SignOf(string html)
    {
        if (Sign.Match(html) is not { Success: true } found)
        {
            Assert.DoesNotContain(">Connection<", html, StringComparison.Ordinal);

            return null;
        }

        string text = found.Groups[1].Value.Trim();
        Assert.Contains(text, signs);

        return text;
    }

    private async Task<string?> OpenedSignAsync(RbacScenario tree, Guid device)
    {
        await using LiveCosemPage page = await OpenAsync(tree, device);
        Assert.Empty(page.Errors);

        return SignOf(await page.HtmlAsync());
    }

    private async Task<LiveCosemPage> OpenAsync(RbacScenario tree, Guid device, string? obis = null)
    {
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission, DeviceProfilePermissions.CosemRead.Permission);

        return await LiveCosemPage.OpenAsync(factory.Services, device, caller, tree.North, obis);
    }

    private Task RenewAsync(params Guid[] connected) =>
        store.RenewAsync(connector, [.. connected.Select(profile => new ConnectedDevice(profile, Stopwatch.GetTimestamp()))], CancellationToken.None);
}
