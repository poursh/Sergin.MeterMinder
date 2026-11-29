using Microsoft.Extensions.DependencyInjection;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.GetMine;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.GetSummary;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.MarkRead;
using Sergin.Administration.Notifications.Domain.Notifications;
using Sergin.Administration.Notifications.Presentation.Blazor.Inbox.Pages;
using Sergin.Administration.Notifications.Presentation.Blazor.Notifications.Components;
using Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Notifications;

/// <summary>
/// The inbox page and the link resolver. The page lists the reader's notifications newest first, twenty to a page,
/// filters, reads on open and reads all; the resolver turns a stored link or subject into a route at render time.
/// Notifications are addressed to one user, never to an audience (the binding rule in <see cref="NotificationReachTests"/>).
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class InboxPageTests(SerginWebApiFactory<Program> factory)
{
    private RbacScenario tree = default!;

    [Fact]
    public async Task Inbox_ListsNewestFirst_AndPages()
    {
        TestCaller reader = await ReaderAsync();
        DateTime now = DateTime.UtcNow;

        for (int index = 0; index < 25; index++)
        {
            await NotificationUiHarness.RaiseAsync(factory, reader.Id, raisedAtUtc: now.AddMinutes(-index), target: $"ROW-{index:00}");
        }

        await NotificationUiHarness.RenderAsync<InboxPage>(factory, reader, async (page, html, _) =>
        {
            await page.StartAsync();

            Assert.Contains("ROW-00", html(), StringComparison.Ordinal);
            Assert.Contains("ROW-19", html(), StringComparison.Ordinal);
            Assert.DoesNotContain("ROW-20", html(), StringComparison.Ordinal);
            Assert.Contains("mud-pagination", html(), StringComparison.Ordinal);

            await page.PageChangedAsync(2);

            Assert.Contains("ROW-20", html(), StringComparison.Ordinal);
            Assert.Contains("ROW-24", html(), StringComparison.Ordinal);
            Assert.DoesNotContain("ROW-00", html(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Inbox_Empty_ShowsTheEmptyState()
    {
        TestCaller reader = await ReaderAsync();

        await NotificationUiHarness.RenderAsync<InboxPage>(factory, reader, async (page, html, _) =>
        {
            await page.StartAsync();

            Assert.Contains("You have no notifications.", html(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Inbox_UnreadFilter_HidesWhatWasRead()
    {
        TestCaller reader = await ReaderAsync();
        Guid read = await NotificationUiHarness.RaiseAsync(factory, reader.Id, target: "WAS-READ");
        await NotificationUiHarness.RaiseAsync(factory, reader.Id, target: "STILL-UNREAD");
        await tree.SendAsync(new MarkNotificationsReadCommand([new NotificationId(read)]), reader);

        await NotificationUiHarness.RenderAsync<InboxPage>(factory, reader, async (page, html, _) =>
        {
            await page.StartAsync();
            Assert.Contains("WAS-READ", html(), StringComparison.Ordinal);

            await page.UnreadOnlyChangedAsync(true);

            Assert.DoesNotContain("WAS-READ", html(), StringComparison.Ordinal);
            Assert.Contains("STILL-UNREAD", html(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Inbox_OpenItem_MarksReadAndLinks()
    {
        TestCaller reader = await ReaderAsync();
        Guid id = await NotificationUiHarness.RaiseAsync(factory, reader.Id, href: "/dm/devices?probe=abc");

        await NotificationUiHarness.RenderAsync<InboxPage>(factory, reader, async (page, html, _) =>
        {
            await page.StartAsync();
            Assert.Contains("href=\"/dm/devices?probe=abc\"", html(), StringComparison.Ordinal);
            Assert.Equal(1, await UnreadAsync(reader));

            await page.OpenItemAsync(await ItemAsync(reader, id));

            Assert.Equal(0, await UnreadAsync(reader));
        });
    }

    [Fact]
    public async Task Inbox_MarkAllRead_ReadsEverything()
    {
        TestCaller reader = await ReaderAsync();
        await NotificationUiHarness.RaiseAsync(factory, reader.Id);
        await NotificationUiHarness.RaiseAsync(factory, reader.Id);

        await NotificationUiHarness.RenderAsync<InboxPage>(factory, reader, async (page, _, _) =>
        {
            await page.StartAsync();
            Assert.Equal(2, await UnreadAsync(reader));

            await page.MarkAllReadAsync();

            Assert.Equal(0, await UnreadAsync(reader));
        });
    }

    [Fact]
    public async Task Inbox_Dispose_Unsubscribes()
    {
        TestCaller reader = await ReaderAsync();

        await NotificationUiHarness.RenderAsync<InboxPage>(factory, reader, async (page, _, _) =>
        {
            await page.StartAsync();
            Assert.True(page.IsSubscribed);

            page.Dispose();

            Assert.False(page.IsSubscribed);
            Assert.False(page.IsPolling);
        });
    }

    [Fact]
    public async Task TaskAlert_NamesTheTaskByItsViewLabel_AndFallsBackToTheRawName()
    {
        TestCaller reader = await ReaderAsync();
        Guid labelled = await NotificationUiHarness.RaiseAsync(factory, reader.Id, task: "dm.device.read-device-profile", target: "MTR-1");
        Guid unknown = await NotificationUiHarness.RaiseAsync(factory, reader.Id, task: "zz.nothing.unknown", target: "MTR-2");

        Assert.Equal($"{DeviceUiTexts.ReadProfile.Default} finished. Records: MTR-1.", (await ItemAsync(reader, labelled)).Body);
        Assert.Equal("zz.nothing.unknown finished. Records: MTR-2.", (await ItemAsync(reader, unknown)).Body);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TaskRunsLink_ShownOnlyToAReaderWhoManagesTasks(bool manages)
    {
        tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = manages
            ? await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, TaskPermissions.Manage.Permission)
            : await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        const string runs = "/sys/tasks/runs?module=dm&run=abc";
        await NotificationUiHarness.RaiseAsync(factory, reader.Id, NotificationImportance.Important, href: runs, target: "RUNS-ONE");

        await NotificationUiHarness.RenderAsync<InboxPage>(factory, reader, async (page, html, _) =>
        {
            await page.StartAsync();

            Assert.Contains("RUNS-ONE", html(), StringComparison.Ordinal);
            Assert.Equal(manages, html().Contains($"href=\"{runs}\"", StringComparison.Ordinal));
        });

        await NotificationUiHarness.RenderAsync<NotificationBanner>(factory, reader, async (banner, html, _) =>
        {
            await banner.StartAsync();

            Assert.Contains("RUNS-ONE", html(), StringComparison.Ordinal);
            Assert.Equal(manages, html().Contains($"href=\"{runs}\"", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void Link_TaskRuns_DroppedWithoutTheManagePermission()
    {
        NotificationLinkResolver resolver = factory.Services.GetRequiredService<NotificationLinkResolver>();

        Assert.Null(resolver.Resolve("/sys/tasks/runs?module=dm&run=1", null, null, null, canOpenTaskRuns: false));
        Assert.Null(resolver.Resolve("/sys/tasks/runs", null, null, null, canOpenTaskRuns: false));
        Assert.Equal("/sys/tasks/runs", resolver.Resolve("/sys/tasks/runs", null, null, null, canOpenTaskRuns: true));
        Assert.Equal("/sys/tasks/runsheet", resolver.Resolve("/sys/tasks/runsheet", null, null, null, canOpenTaskRuns: false));
    }

    [Fact]
    public void Link_SubjectResolvesToDetailRoute()
    {
        NotificationLinkResolver resolver = factory.Services.GetRequiredService<NotificationLinkResolver>();
        var device = Guid.CreateVersion7();

        Assert.Equal($"/dm/devices/{device}", resolver.Resolve(null, "dm", "Device", device, canOpenTaskRuns: false));
    }

    [Fact]
    public void Link_HrefUsedAsGiven_AndItWinsOverTheSubject()
    {
        NotificationLinkResolver resolver = factory.Services.GetRequiredService<NotificationLinkResolver>();

        Assert.Equal("/sys/tasks/runs?module=dm&run=1", resolver.Resolve("/sys/tasks/runs?module=dm&run=1", "dm", "Device", Guid.CreateVersion7(), canOpenTaskRuns: true));
    }

    [Theory]
    [InlineData(null, null, null, false)]
    [InlineData(null, "dm", "NoSuchRoot", true)]
    [InlineData(null, "zz", "Device", true)]
    [InlineData("https://elsewhere.example/x", null, null, false)]
    [InlineData("//elsewhere.example/x", null, null, false)]
    [InlineData("/\t/elsewhere.example/x", null, null, false)]
    [InlineData("/\n/elsewhere.example/x", null, null, false)]
    [InlineData("/\r/elsewhere.example/x", null, null, false)]
    [InlineData("/\\elsewhere.example/x", null, null, false)]
    [InlineData("/ok/\\elsewhere.example", null, null, false)]
    public void Link_NothingResolvable_IsNoLink(string? href, string? schema, string? root, bool withId)
    {
        NotificationLinkResolver resolver = factory.Services.GetRequiredService<NotificationLinkResolver>();

        Assert.Null(resolver.Resolve(href, schema, root, withId ? Guid.CreateVersion7() : null, canOpenTaskRuns: true));
    }

    private async Task<int> UnreadAsync(TestCaller reader) =>
        (await tree.SendAsync(new GetMyNotificationSummaryQuery(), reader)).UnreadCount;

    private async Task<InboxItem> ItemAsync(TestCaller reader, Guid id)
    {
        ListQueryResponse<InboxItem> page = await tree.SendAsync(new GetMyInboxQueryCommand(Paggination.Create(50, 1)), reader);

        return page.Data.Single(item => item.Id == id);
    }

    // A reader with a grant in a tree of its own: nothing of this suite reaches another test's inbox.
    private async Task<TestCaller> ReaderAsync()
    {
        tree = await RbacScenario.BuildAsync(factory);

        return await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
    }
}
