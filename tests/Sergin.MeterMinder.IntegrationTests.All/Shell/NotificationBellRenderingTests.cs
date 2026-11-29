using Microsoft.Extensions.DependencyInjection;
using Sergin.Administration.Notifications.Application;
using Sergin.Administration.Notifications.Presentation.Blazor.Notifications.Components;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Notifications;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Shell;

/// <summary>
/// The app bar's notification bell. Like the activity indicator it is not prerendered: it loads after the circuit's first
/// render, driven here by hand (<c>StartAsync</c>). It never breaks the shell: an anonymous viewer renders nothing, and a
/// closing circuit stops listening and polling. Every notification is addressed to one user, never to an audience.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class NotificationBellRenderingTests(SerginWebApiFactory<Program> factory)
{
    private const string Marker = "sergin-notification-bell";

    [Fact]
    public async Task Bell_NotPrerendered()
    {
        using HttpClient client = factory.CreateClient();

        string html = await client.GetStringAsync(new Uri("/dm/devices", UriKind.Relative));

        Assert.DoesNotContain(Marker, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bell_ShowsUnreadBadge()
    {
        TestCaller reader = await ReaderAsync();
        await NotificationUiHarness.RaiseAsync(factory, reader.Id);
        await NotificationUiHarness.RaiseAsync(factory, reader.Id);

        await NotificationUiHarness.RenderAsync<NotificationBell>(factory, reader, async (bell, html, _) =>
        {
            Assert.DoesNotContain(Marker, html(), StringComparison.Ordinal);

            await bell.StartAsync();

            Assert.Contains(Marker, html(), StringComparison.Ordinal);
            Assert.Contains("aria-label=\"Notifications, 2 unread\"", html(), StringComparison.Ordinal);
            Assert.Matches(@"class=""mud-badge [^""]*""[^>]*>\s*2\s*<", html());
            Assert.True(bell.IsSubscribed);
            Assert.True(bell.IsPolling);
        });
    }

    [Fact]
    public async Task Bell_NoNotifications_ShowsNoBadge()
    {
        TestCaller reader = await ReaderAsync();

        await NotificationUiHarness.RenderAsync<NotificationBell>(factory, reader, async (bell, html, _) =>
        {
            await bell.StartAsync();

            Assert.Contains("aria-label=\"Notifications, 0 unread\"", html(), StringComparison.Ordinal);
            Assert.DoesNotContain("mud-badge ", html(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Bell_SignalReloads()
    {
        TestCaller reader = await ReaderAsync();

        await NotificationUiHarness.RenderAsync<NotificationBell>(factory, reader, async (bell, html, services) =>
        {
            await bell.StartAsync();
            Assert.Contains("aria-label=\"Notifications, 0 unread\"", html(), StringComparison.Ordinal);

            await NotificationUiHarness.RaiseAsync(factory, reader.Id);
            services.GetRequiredService<INotificationSignal>().Publish(reader.Id);

            await NotificationUiHarness.WaitForAsync(() => html().Contains("Notifications, 1 unread", StringComparison.Ordinal));

            Assert.Contains("aria-label=\"Notifications, 1 unread\"", html(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Bell_BroadcastReloads_AnotherUsersSignalDoesNot()
    {
        TestCaller reader = await ReaderAsync();

        await NotificationUiHarness.RenderAsync<NotificationBell>(factory, reader, async (bell, html, services) =>
        {
            await bell.StartAsync();
            INotificationSignal signal = services.GetRequiredService<INotificationSignal>();
            await NotificationUiHarness.RaiseAsync(factory, reader.Id);

            signal.Publish(new TestCaller().Id);
            await Task.Delay(300);
            Assert.Contains("aria-label=\"Notifications, 0 unread\"", html(), StringComparison.Ordinal);

            signal.PublishBroadcast();
            await NotificationUiHarness.WaitForAsync(() => html().Contains("Notifications, 1 unread", StringComparison.Ordinal));

            Assert.Contains("aria-label=\"Notifications, 1 unread\"", html(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Bell_MarkAllRead_ClearsTheBadge()
    {
        TestCaller reader = await ReaderAsync();
        await NotificationUiHarness.RaiseAsync(factory, reader.Id);

        await NotificationUiHarness.RenderAsync<NotificationBell>(factory, reader, async (bell, html, _) =>
        {
            await bell.StartAsync();
            Assert.Contains("aria-label=\"Notifications, 1 unread\"", html(), StringComparison.Ordinal);

            await bell.MarkAllReadAsync();
            await NotificationUiHarness.WaitForAsync(() => html().Contains("Notifications, 0 unread", StringComparison.Ordinal));

            Assert.Contains("aria-label=\"Notifications, 0 unread\"", html(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Bell_Dispose_Unsubscribes_AndStopsPolling()
    {
        TestCaller reader = await ReaderAsync();

        await NotificationUiHarness.RenderAsync<NotificationBell>(factory, reader, async (bell, html, services) =>
        {
            await bell.StartAsync();
            Assert.True(bell.IsSubscribed);
            Assert.True(bell.IsPolling);

            bell.Dispose();

            Assert.False(bell.IsSubscribed);
            Assert.False(bell.IsPolling);

            // A signal after the circuit closed reaches no handler and starts no read.
            await NotificationUiHarness.RaiseAsync(factory, reader.Id);
            services.GetRequiredService<INotificationSignal>().Publish(reader.Id);
            await bell.ReloadAsync();
            Assert.Contains("aria-label=\"Notifications, 0 unread\"", html(), StringComparison.Ordinal);
            Assert.False(bell.IsPolling);
        });
    }

    [Fact]
    public async Task AnAnonymousViewer_GetsNothing_AndIsNotSubscribed()
    {
        await NotificationUiHarness.RenderAsync<NotificationBell>(factory, ClaimsPrincipalUserContext.Anonymous, async (bell, html, _) =>
        {
            await bell.StartAsync();

            Assert.DoesNotContain(Marker, html(), StringComparison.Ordinal);
            Assert.False(bell.IsSubscribed);
        });
    }

    // A reader with a grant in a tree of its own: nothing of this suite reaches another test's inbox.
    private async Task<TestCaller> ReaderAsync()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);

        return await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
    }
}
