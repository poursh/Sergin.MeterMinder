using MediatR;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sergin.Administration.Notifications.Application;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.GetMine;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.GetSummary;
using Sergin.Administration.Notifications.Presentation.Blazor.Notifications.Components;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Events;
using Sergin.MeterMinder.IntegrationTests.All.Notifications;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.Shell;

/// <summary>
/// The inbox's section of the app bar panel: the watcher that reports the unread count to the panel, the actions that
/// mark everything read, and the inbox body closing the panel when a notification is opened. Like the panel the watcher is
/// not prerendered: it loads after the circuit's first render, driven here by hand (<c>StartAsync</c>), and reports through
/// the section context the harness cascades. Every notification is addressed to one user, never to an audience.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class NotificationPanelSectionTests(SerginWebApiFactory<Program> factory)
{
    private const string Marker = "sergin-app-bar-panel";

    private RbacScenario tree = default!;

    [Fact]
    public async Task Watcher_NotPrerendered()
    {
        using HttpClient client = factory.CreateClient();

        string html = await client.GetStringAsync(new Uri("/dm/devices", UriKind.Relative));

        Assert.DoesNotContain(Marker, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Watcher_ReportsUnread()
    {
        TestCaller reader = await ReaderAsync();
        await NotificationUiHarness.RaiseAsync(factory, reader.Id);
        await NotificationUiHarness.RaiseAsync(factory, reader.Id);

        await NotificationUiHarness.RenderAsync<NotificationPanelWatcher>(factory, reader, async (watcher, panel, _, _) =>
        {
            Assert.Null(panel.Report);

            await watcher.StartAsync();

            Assert.Equal<(bool Attention, string? Label)?>((true, "Notifications, 2 unread"), panel.Report);
            Assert.Equal(2, watcher.Unread);
            Assert.True(watcher.IsSubscribed);
            Assert.True(watcher.IsPolling);
        });
    }

    [Fact]
    public async Task Watcher_NoNotifications_ReportsNoAttention()
    {
        TestCaller reader = await ReaderAsync();

        await NotificationUiHarness.RenderAsync<NotificationPanelWatcher>(factory, reader, async (watcher, panel, _, _) =>
        {
            await watcher.StartAsync();

            Assert.Equal<(bool Attention, string? Label)?>((false, "Notifications, 0 unread"), panel.Report);
        });
    }

    [Fact]
    public async Task Watcher_SignalReloads()
    {
        TestCaller reader = await ReaderAsync();

        await NotificationUiHarness.RenderAsync<NotificationPanelWatcher>(factory, reader, async (watcher, panel, _, services) =>
        {
            await watcher.StartAsync();
            Assert.Equal("Notifications, 0 unread", panel.Report?.Label);

            await NotificationUiHarness.RaiseAsync(factory, reader.Id);
            services.GetRequiredService<INotificationSignal>().Publish(reader.Id);

            await NotificationUiHarness.WaitForAsync(() => panel.Report?.Label == "Notifications, 1 unread");

            Assert.Equal("Notifications, 1 unread", panel.Report?.Label);
        });
    }

    [Fact]
    public async Task Watcher_BroadcastReloads_AnotherUsersSignalDoesNot()
    {
        TestCaller reader = await ReaderAsync();

        await NotificationUiHarness.RenderAsync<NotificationPanelWatcher>(factory, reader, async (watcher, panel, _, services) =>
        {
            await watcher.StartAsync();
            INotificationSignal signal = services.GetRequiredService<INotificationSignal>();
            await NotificationUiHarness.RaiseAsync(factory, reader.Id);

            signal.Publish(new TestCaller().Id);
            await Task.Delay(300);
            Assert.Equal("Notifications, 0 unread", panel.Report?.Label);

            signal.PublishBroadcast();
            await NotificationUiHarness.WaitForAsync(() => panel.Report?.Label == "Notifications, 1 unread");

            Assert.Equal("Notifications, 1 unread", panel.Report?.Label);
        });
    }

    [Fact]
    public async Task Actions_RenderEnabled_WhenTheSummaryAlreadyHoldsUnread()
    {
        TestCaller reader = await ReaderAsync();
        await NotificationUiHarness.RaiseAsync(factory, reader.Id);

        // The watcher's read, done before the actions mount (they mount when the modal opens); no StartAsync on the actions.
        await NotificationUiHarness.RenderWatcherAndActionsAsync(
            factory,
            reader,
            (_, actions, _, html, _) =>
            {
                Assert.Equal(1, actions.Unread);
                Assert.DoesNotContain("disabled", html(), StringComparison.Ordinal);

                return Task.CompletedTask;
            },
            async services =>
            {
                ErrorOr.ErrorOr<NotificationSummary> summary = await services.GetRequiredService<NotificationSummarySource>().GetAsync();
                Assert.False(summary.IsError);
            });
    }

    [Fact]
    public async Task Actions_MarkAllRead_ClearsTheReport()
    {
        TestCaller reader = await ReaderAsync();
        await NotificationUiHarness.RaiseAsync(factory, reader.Id);

        await NotificationUiHarness.RenderWatcherAndActionsAsync(factory, reader, async (watcher, actions, panel, _, _) =>
        {
            await watcher.StartAsync();
            await actions.StartAsync();
            Assert.Equal<(bool Attention, string? Label)?>((true, "Notifications, 1 unread"), panel.Report);
            Assert.Equal(1, actions.Unread);

            await actions.MarkAllReadAsync();
            await NotificationUiHarness.WaitForAsync(() => panel.Report == (false, "Notifications, 0 unread"));

            Assert.Equal<(bool Attention, string? Label)?>((false, "Notifications, 0 unread"), panel.Report);
            Assert.Equal(0, actions.Unread);
        });
    }

    [Fact]
    public async Task Watcher_FailedSummary_HidesTheSectionOnly()
    {
        TestCaller reader = await ReaderAsync();
        await NotificationUiHarness.RaiseAsync(factory, reader.Id);

        await using WebApplicationFactory<Program> refusing = factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                OutboxTestHost.RemoveRelayService(services);
                ServiceDescriptor registered = services.Last(descriptor => descriptor.ServiceType == typeof(ISerginDispatcher));
                services.Replace(ServiceDescriptor.Scoped<ISerginDispatcher>(provider => new SummaryRefusingDispatcher(
                    (ISerginDispatcher)ActivatorUtilities.CreateInstance(provider, registered.ImplementationType!))));
            }));

        await NotificationUiHarness.RenderAsync<NotificationPanelWatcher>(refusing, reader, async (watcher, panel, _, _) =>
        {
            await watcher.StartAsync();

            Assert.True(panel.Hidden);
            Assert.Null(panel.Report);
            Assert.Equal(0, watcher.Unread);
        });
    }

    [Fact]
    public async Task Watcher_Dispose_Unsubscribes_AndStopsPolling()
    {
        TestCaller reader = await ReaderAsync();

        await NotificationUiHarness.RenderAsync<NotificationPanelWatcher>(factory, reader, async (watcher, panel, _, services) =>
        {
            await watcher.StartAsync();
            Assert.True(watcher.IsSubscribed);
            Assert.True(watcher.IsPolling);

            watcher.Dispose();

            Assert.False(watcher.IsSubscribed);
            Assert.False(watcher.IsPolling);

            // A signal after the circuit closed reaches no handler and starts no read.
            await NotificationUiHarness.RaiseAsync(factory, reader.Id);
            services.GetRequiredService<INotificationSignal>().Publish(reader.Id);
            await watcher.ReloadAsync();
            Assert.Equal("Notifications, 0 unread", panel.Report?.Label);
            Assert.False(watcher.IsPolling);
        });
    }

    [Fact]
    public async Task AnAnonymousViewer_ReportsNothing_AndIsNotSubscribed()
    {
        await NotificationUiHarness.RenderAsync<NotificationPanelWatcher>(factory, ClaimsPrincipalUserContext.Anonymous, async (watcher, panel, _, _) =>
        {
            await watcher.StartAsync();

            Assert.Null(panel.Report);
            Assert.False(panel.Hidden);
            Assert.False(watcher.IsSubscribed);
        });
    }

    [Fact]
    public async Task Inbox_OpeningANotification_ClosesThePanel()
    {
        TestCaller reader = await ReaderAsync();
        Guid id = await NotificationUiHarness.RaiseAsync(factory, reader.Id);

        await NotificationUiHarness.RenderAsync<NotificationInbox>(factory, reader, async (inbox, panel, _, _) =>
        {
            await inbox.StartAsync();
            Assert.Equal(0, panel.Closes);

            ListQueryResponse<InboxItem> page = await tree.SendAsync(new GetMyInboxQueryCommand(Paggination.Create(50, 1)), reader);
            await inbox.OpenItemAsync(page.Data.Single(item => item.Id == id));

            Assert.Equal(1, panel.Closes);
        });
    }

    // A reader with a grant in a tree of its own: nothing of this suite reaches another test's inbox.
    private async Task<TestCaller> ReaderAsync()
    {
        tree = await RbacScenario.BuildAsync(factory);

        return await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
    }

    /// <summary>Refuses the summary read, as a store that cannot be read would; every other request passes.</summary>
    private sealed class SummaryRefusingDispatcher(ISerginDispatcher inner) : ISerginDispatcher
    {
        public Task<ErrorOr.ErrorOr<TResponse>> SendAsync<TResponse>(
            IRequest<ErrorOr.ErrorOr<TResponse>> request, CancellationToken cancellationToken = default) =>
            request is GetMyNotificationSummaryQuery
                ? Task.FromResult<ErrorOr.ErrorOr<TResponse>>(ErrorOr.Error.Failure("test.summary-read-failed"))
                : inner.SendAsync(request, cancellationToken);

        public Task<ErrorOr.ErrorOr<Versioned<TResponse>>> SendVersionedAsync<TResponse>(
            IRequest<ErrorOr.ErrorOr<TResponse>> request, RowVersion? expected = null, CancellationToken cancellationToken = default) =>
            inner.SendVersionedAsync(request, expected, cancellationToken);
    }
}
