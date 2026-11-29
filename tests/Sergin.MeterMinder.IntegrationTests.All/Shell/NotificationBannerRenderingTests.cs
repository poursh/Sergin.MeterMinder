using Microsoft.Extensions.DependencyInjection;
using Sergin.Administration.Notifications.Application;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.Send;
using Sergin.Administration.Notifications.Domain.Notifications;
using Sergin.Administration.Notifications.Presentation.Blazor.Notifications.Components;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Notifications;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Shell;

/// <summary>
/// The banner above every page: the oldest important notification the reader has not acknowledged, one at a time.
/// Not prerendered, like the app bar panel. Every notification is addressed to one user or sent inside the test's own
/// <see cref="RbacScenario"/> tree, never to the real Root.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class NotificationBannerRenderingTests(SerginWebApiFactory<Program> factory)
{
    private const string Marker = "sergin-notification-banner";

    [Fact]
    public async Task Banner_NotPrerendered()
    {
        using HttpClient client = factory.CreateClient();

        string html = await client.GetStringAsync(new Uri("/dm/devices", UriKind.Relative));

        Assert.DoesNotContain(Marker, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Banner_ShowsImportantUnacknowledged()
    {
        TestCaller reader = await ReaderAsync();
        await NotificationUiHarness.RaiseAsync(factory, reader.Id, NotificationImportance.Normal, target: "NORMAL-ONE");
        await NotificationUiHarness.RaiseAsync(factory, reader.Id, NotificationImportance.Important, target: "IMPORTANT-ONE");

        await NotificationUiHarness.RenderAsync<NotificationBanner>(factory, reader, async (banner, html, _) =>
        {
            Assert.DoesNotContain(Marker, html(), StringComparison.Ordinal);

            await banner.StartAsync();

            Assert.Contains(Marker, html(), StringComparison.Ordinal);
            Assert.Contains("IMPORTANT-ONE", html(), StringComparison.Ordinal);
            Assert.DoesNotContain("NORMAL-ONE", html(), StringComparison.Ordinal);
            Assert.Contains("Acknowledge", html(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Banner_Acknowledge_ShowsNext()
    {
        TestCaller reader = await ReaderAsync();
        DateTime now = DateTime.UtcNow;
        await NotificationUiHarness.RaiseAsync(factory, reader.Id, NotificationImportance.Important, now.AddHours(-2), target: "OLDER-ONE");
        await NotificationUiHarness.RaiseAsync(factory, reader.Id, NotificationImportance.Important, now.AddHours(-1), target: "NEWER-ONE");

        await NotificationUiHarness.RenderAsync<NotificationBanner>(factory, reader, async (banner, html, _) =>
        {
            await banner.StartAsync();
            Assert.Contains("OLDER-ONE", html(), StringComparison.Ordinal);
            Assert.DoesNotContain("NEWER-ONE", html(), StringComparison.Ordinal);

            await banner.AcknowledgeAsync();
            await NotificationUiHarness.WaitForAsync(() => html().Contains("NEWER-ONE", StringComparison.Ordinal));

            Assert.DoesNotContain("OLDER-ONE", html(), StringComparison.Ordinal);
            Assert.Contains("NEWER-ONE", html(), StringComparison.Ordinal);

            await banner.AcknowledgeAsync();
            await NotificationUiHarness.WaitForAsync(() => !html().Contains(Marker, StringComparison.Ordinal));

            Assert.DoesNotContain(Marker, html(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Banner_RootAdminRegionalMessage_NotShown()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller admin = await tree.CreateGrantedCallerAsync(tree.Company, RbacScenario.Read);
        TestCaller regional = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        string title = $"REGIONAL-{Guid.NewGuid():N}"[..20];

        await tree.SendAsync(
            new SendMessageCommand(tree.North, new MessageTitle(title), new MessageBody("body"), NotificationImportance.Important, null));

        await NotificationUiHarness.RenderAsync<NotificationBanner>(factory, admin, async (banner, html, _) =>
        {
            await banner.StartAsync();

            Assert.DoesNotContain(Marker, html(), StringComparison.Ordinal);
            Assert.DoesNotContain(title, html(), StringComparison.Ordinal);
        });

        await NotificationUiHarness.RenderAsync<NotificationBanner>(factory, regional, async (banner, html, _) =>
        {
            await banner.StartAsync();

            Assert.Contains(title, html(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Banner_Dispose_Unsubscribes()
    {
        TestCaller reader = await ReaderAsync();

        await NotificationUiHarness.RenderAsync<NotificationBanner>(factory, reader, async (banner, _, _) =>
        {
            await banner.StartAsync();
            Assert.True(banner.IsSubscribed);
            Assert.True(banner.IsPolling);

            banner.Dispose();

            Assert.False(banner.IsSubscribed);
            Assert.False(banner.IsPolling);
        });
    }

    [Fact]
    public async Task WatcherAndBanner_ShareOneSummaryLoad_PerStartAndPerSignal()
    {
        TestCaller reader = await ReaderAsync();
        await NotificationUiHarness.RaiseAsync(factory, reader.Id, NotificationImportance.Important, target: "FIRST-ONE");

        await NotificationUiHarness.RenderWatcherAndBannerAsync(factory, reader, async (watcher, banner, panel, html, services) =>
        {
            NotificationSummarySource summary = services.GetRequiredService<NotificationSummarySource>();

            await watcher.StartAsync();
            await banner.StartAsync();

            Assert.Equal<(bool Attention, string? Label)?>((true, "Notifications, 1 unread"), panel.Report);
            Assert.Contains("FIRST-ONE", html(), StringComparison.Ordinal);
            Assert.Equal(1, summary.Loads);

            await NotificationUiHarness.RaiseAsync(factory, reader.Id, target: "SECOND-ONE");
            services.GetRequiredService<INotificationSignal>().Publish(reader.Id);
            await NotificationUiHarness.WaitForAsync(() =>
                panel.Report?.Label == "Notifications, 2 unread" && watcher.IsIdle && banner.IsIdle);

            Assert.Equal<(bool Attention, string? Label)?>((true, "Notifications, 2 unread"), panel.Report);
            Assert.Equal(2, summary.Loads);
        });
    }

    private async Task<TestCaller> ReaderAsync()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);

        return await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
    }
}
