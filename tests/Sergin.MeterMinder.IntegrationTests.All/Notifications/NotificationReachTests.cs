using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.Administration.Notifications.Application;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.GetMine;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.GetSummary;
using Sergin.Administration.Notifications.Domain.Notifications;
using Sergin.Administration.UserAccess.Application.Contracts.Scopes.Commands.Delete;
using Sergin.Administration.UserAccess.Application.Contracts.Users.Assignments.Commands.Revoke;
using Sergin.Administration.UserAccess.Domain.Scopes;
using Sergin.Administration.UserAccess.Domain.Users;
using Sergin.Administration.UserAccess.Domain.Users.Assignments;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.Domain.Users;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Notifications;

/// <summary>
/// Spec section 5, read time, on the tree Company &gt; North &gt; Feeder 1/2, plus South: who sees a notification in
/// the inbox and the summary, and who gets the banner. Every reader is a fresh user with grants in a fresh tree, so the
/// rows other tests leave in the shared database stay out of reach.
/// <para>
/// <b>Binding rule for every test in this suite</b>: never raise an audience notification to the real Root scope, or to
/// any scope outside the test's own <see cref="RbacScenario"/> tree. Every tree hangs under the real Root, so such a row
/// is visible to every reader here (an ancestor of their grants) and, if Important, banners for all of them, breaking
/// the exact unread counts, totals, page order and banner checks below. Address an audience inside your own tree, or
/// a user recipient.
/// </para>
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class NotificationReachTests(SerginWebApiFactory<Program> factory)
{
    private const string Kind = "sys.task.succeeded";

    [Fact]
    public async Task Reach_UserRecipient_OnlyThatUser()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller recipient = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        TestCaller other = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        Guid id = await RaiseAsync(recipient.Id.Value, null);

        Assert.Contains(id, await InboxIdsAsync(tree, recipient));
        Assert.DoesNotContain(id, await InboxIdsAsync(tree, other));
    }

    [Fact]
    public async Task Reach_ScopeAudience_FeederOperatorSees()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller feeder = await tree.CreateGrantedCallerAsync(tree.Feeder1, RbacScenario.Read);

        Guid id = await RaiseAsync(null, tree.North, importance: NotificationImportance.Important);

        InboxItem item = Assert.Single(await InboxAsync(tree, feeder), i => i.Id == id);
        Assert.True(item.NeedsAcknowledge);
        Assert.Equal(id, (await SummaryAsync(tree, feeder)).Banner?.Id);
    }

    [Fact]
    public async Task Reach_ScopeAudience_NorthManagerSees()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller manager = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        Guid id = await RaiseAsync(null, tree.North, importance: NotificationImportance.Important);

        Assert.Contains(id, await InboxIdsAsync(tree, manager));
        Assert.Equal(id, (await SummaryAsync(tree, manager)).Banner?.Id);
    }

    [Fact]
    public async Task Reach_ScopeAudience_RootAdminSeesWithoutBanner()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller admin = await tree.CreateGrantedCallerAsync(tree.Company, RbacScenario.Read);

        Guid id = await RaiseAsync(null, tree.North, importance: NotificationImportance.Important);

        InboxItem item = Assert.Single(await InboxAsync(tree, admin), i => i.Id == id);
        Assert.False(item.IsRead);
        Assert.False(item.NeedsAcknowledge);

        NotificationSummary summary = await SummaryAsync(tree, admin);
        Assert.Null(summary.Banner);
        Assert.Equal(1, summary.UnreadCount);
    }

    [Fact]
    public async Task Reach_ScopeAudience_SouthUserDoesNotSee()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller south = await tree.CreateGrantedCallerAsync(tree.South, RbacScenario.Read);

        Guid north = await RaiseAsync(null, tree.North);
        Guid feeder = await RaiseAsync(null, tree.Feeder1);

        IReadOnlyCollection<Guid> seen = await InboxIdsAsync(tree, south);
        Assert.DoesNotContain(north, seen);
        Assert.DoesNotContain(feeder, seen);
    }

    [Fact]
    public async Task Reach_LaterJoiner_Sees()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Guid id = await RaiseAsync(null, tree.North);

        TestCaller joiner = await tree.CreateGrantedCallerAsync(tree.Feeder2, RbacScenario.Read);

        Assert.Contains(id, await InboxIdsAsync(tree, joiner));
    }

    [Fact]
    public async Task Reach_RevokedGrant_Hidden()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Guid role = await tree.CreateRoleAsync(tree.North, "operator", inheritable: true, RbacScenario.Read);
        Guid user = await tree.CreateUserAsync("revoked");
        Guid assignment = (await tree.AssignAsync(user, role, tree.North, includeSubtree: true)).Value.Id;
        TestCaller reader = new() { Id = new UserId(user) };

        Guid id = await RaiseAsync(null, tree.North);
        Assert.Contains(id, await InboxIdsAsync(tree, reader));

        await tree.SendAsync(new RevokeAssignmentCommand(new UserInternalId(user), new RoleAssignmentId(assignment)));

        Assert.DoesNotContain(id, await InboxIdsAsync(tree, reader));
    }

    [Fact]
    public async Task Reach_PermissionAudience_HolderWithoutPermission_DoesNotSee()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        TestCaller holder = await tree.CreateGrantedCallerAsync(tree.Feeder1, RbacScenario.Update);

        Guid id = await RaiseAsync(null, tree.North, RbacScenario.Update);

        Assert.DoesNotContain(id, await InboxIdsAsync(tree, reader));
        Assert.Contains(id, await InboxIdsAsync(tree, holder));
    }

    [Fact]
    public async Task Reach_PermissionAudience_GrantAboveWithPermission_Sees()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller admin = await tree.CreateGrantedCallerAsync(tree.Company, RbacScenario.Update);

        Guid id = await RaiseAsync(null, tree.North, RbacScenario.Update, NotificationImportance.Important);

        InboxItem item = Assert.Single(await InboxAsync(tree, admin), i => i.Id == id);
        Assert.False(item.NeedsAcknowledge);
        Assert.Null((await SummaryAsync(tree, admin)).Banner);
    }

    [Fact]
    public async Task Reach_PermissionAudience_ScopeOnlyGrantAbove_DoesNotSee()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Guid role = await tree.CreateRoleAsync(tree.Company, "company-only", inheritable: true, RbacScenario.Update);
        Guid user = await tree.CreateUserAsync("scope-only");
        Assert.False((await tree.AssignAsync(user, role, tree.Company, includeSubtree: false)).IsError);
        TestCaller reader = new() { Id = new UserId(user) };

        Guid id = await RaiseAsync(null, tree.North, RbacScenario.Update);

        Assert.DoesNotContain(id, await InboxIdsAsync(tree, reader));
    }

    [Fact]
    public async Task Reach_DeletedScope_Hidden()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller manager = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        Guid id = await RaiseAsync(null, tree.Feeder2);
        Assert.Contains(id, await InboxIdsAsync(tree, manager));

        ErrorOr<Deleted> deleted = await tree.TrySendAsync(new DeleteScopeCommand(new ScopeId(tree.Feeder2), Cascade: true));
        Assert.False(deleted.IsError, deleted.IsError ? deleted.FirstError.Description : string.Empty);

        Assert.DoesNotContain(id, await InboxIdsAsync(tree, manager));
    }

    [Fact]
    public async Task Reach_UserGrantedAboveAndBelow_SeesOnceWithBanner()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Guid above = await tree.CreateRoleAsync(tree.Company, "company-reader", inheritable: true, RbacScenario.Read);
        Guid below = await tree.CreateRoleAsync(tree.Feeder1, "feeder-reader", inheritable: true, RbacScenario.Read);
        Guid user = await tree.CreateUserAsync("both");
        Assert.False((await tree.AssignAsync(user, above, tree.Company, includeSubtree: true)).IsError);
        Assert.False((await tree.AssignAsync(user, below, tree.Feeder1, includeSubtree: true)).IsError);
        TestCaller reader = new() { Id = new UserId(user) };

        Guid id = await RaiseAsync(null, tree.North, importance: NotificationImportance.Important);

        InboxItem item = Assert.Single(await InboxAsync(tree, reader), i => i.Id == id);
        Assert.True(item.NeedsAcknowledge);

        NotificationSummary summary = await SummaryAsync(tree, reader);
        Assert.Equal(id, summary.Banner?.Id);
        Assert.Equal(1, summary.UnreadCount);
    }

    [Fact]
    public async Task Summary_CountsOnlyVisible()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        TestCaller other = await tree.CreateGrantedCallerAsync(tree.South, RbacScenario.Read);

        await RaiseAsync(reader.Id.Value, null);
        Guid read = await RaiseAsync(reader.Id.Value, null);
        await RaiseAsync(null, tree.Feeder1);
        await RaiseAsync(other.Id.Value, null);
        await RaiseAsync(null, tree.South);
        await RaiseAsync(null, tree.North, RbacScenario.Update);
        await RaiseAsync(reader.Id.Value, null, expiresAtUtc: DateTime.UtcNow.AddMinutes(-1));
        await RetractAsync(await RaiseAsync(reader.Id.Value, null));
        await MarkReadAsync(read, reader.Id);

        Assert.Equal(2, (await SummaryAsync(tree, reader)).UnreadCount);
    }

    [Fact]
    public async Task Summary_RetractedImportant_NoBanner()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller manager = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        Guid id = await RaiseAsync(null, tree.North, importance: NotificationImportance.Important);
        Assert.Equal(id, (await SummaryAsync(tree, manager)).Banner?.Id);

        await RetractAsync(id);

        NotificationSummary summary = await SummaryAsync(tree, manager);
        Assert.Null(summary.Banner);
        Assert.Equal(0, summary.UnreadCount);
        Assert.DoesNotContain(id, await InboxIdsAsync(tree, manager));
    }

    [Fact]
    public async Task Reach_Expired_Hidden()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller manager = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        Guid expired = await RaiseAsync(null, tree.North, expiresAtUtc: DateTime.UtcNow.AddMinutes(-1));
        Guid live = await RaiseAsync(null, tree.North, expiresAtUtc: DateTime.UtcNow.AddHours(1));

        IReadOnlyCollection<Guid> seen = await InboxIdsAsync(tree, manager);
        Assert.DoesNotContain(expired, seen);
        Assert.Contains(live, seen);
    }

    [Fact]
    public async Task Summary_BannerIsOldestUnacknowledgedImportant()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        DateTime now = DateTime.UtcNow;

        Guid acknowledged = await RaiseAsync(reader.Id.Value, null, importance: NotificationImportance.Important, raisedAtUtc: now.AddHours(-3));
        await RaiseAsync(reader.Id.Value, null, raisedAtUtc: now.AddHours(-2));
        Guid oldest = await RaiseAsync(null, tree.North, importance: NotificationImportance.Important, raisedAtUtc: now.AddHours(-1));
        await RaiseAsync(reader.Id.Value, null, importance: NotificationImportance.Important, raisedAtUtc: now);
        await AcknowledgeAsync(acknowledged, reader.Id);

        NotificationSummary summary = await SummaryAsync(tree, reader);

        Assert.Equal(oldest, summary.Banner?.Id);
        Assert.Equal(3, summary.UnreadCount);
    }

    [Fact]
    public async Task Inbox_PagesWithMixedRecipients()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        var stranger = Guid.CreateVersion7();
        DateTime start = DateTime.UtcNow.AddHours(-1);
        List<Guid> visible = [];

        for (int i = 0; i < 25; i++)
        {
            DateTime raised = start.AddMinutes(i);
            Guid audience = i % 3 == 0 ? tree.Feeder1 : tree.North;
            visible.Add(i % 2 == 0
                ? await RaiseAsync(reader.Id.Value, null, raisedAtUtc: raised)
                : await RaiseAsync(null, audience, raisedAtUtc: raised));
        }

        for (int i = 0; i < 10; i++)
        {
            _ = i % 2 == 0 ? await RaiseAsync(stranger, null) : await RaiseAsync(null, tree.South);
        }

        List<Guid> paged = [];

        for (int page = 1; page <= 3; page++)
        {
            ListQueryResponse<InboxItem> response = await tree.SendAsync(new GetMyInboxQueryCommand(Paggination.Create(10, page)), reader);

            Assert.Equal(25, response.Total);
            Assert.Equal(page == 3 ? 5 : 10, response.Data.Count);
            paged.AddRange(response.Data.Select(item => item.Id));
        }

        Assert.Equal([.. Enumerable.Reverse(visible)], paged);
    }

    [Fact]
    public async Task Inbox_UnreadOnlyAndKind_Filter()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        Guid read = await RaiseAsync(reader.Id.Value, null);
        Guid unread = await RaiseAsync(reader.Id.Value, null);
        Guid failed = await RaiseAsync(reader.Id.Value, null, kind: "sys.task.failed");
        await MarkReadAsync(read, reader.Id);

        ListQueryResponse<InboxItem> unreadOnly = await tree.SendAsync(
            new GetMyInboxQueryCommand(Paggination.Create(50, 1), unreadOnly: true), reader);
        ListQueryResponse<InboxItem> byKind = await tree.SendAsync(
            new GetMyInboxQueryCommand(Paggination.Create(50, 1), kind: "sys.task.failed"), reader);

        Assert.Equal([failed, unread], unreadOnly.Data.Select(item => item.Id));
        Assert.Equal([failed], byKind.Data.Select(item => item.Id));
        Assert.True((await InboxAsync(tree, reader)).Single(item => item.Id == read).IsRead);
    }

    [Fact]
    public async Task Reach_SystemIdentity_HasNoInbox()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestSystemCaller system = new();
        await RaiseAsync(system.Id.Value, null);

        Assert.Empty((await tree.SendAsync(new GetMyInboxQueryCommand(Paggination.Create(10, 1)), system)).Data);
        Assert.Equal(0, (await tree.SendAsync(new GetMyNotificationSummaryQuery(), system)).UnreadCount);
    }

    private static async Task<IReadOnlyCollection<InboxItem>> InboxAsync(RbacScenario tree, TestCaller caller) =>
        (await tree.SendAsync(new GetMyInboxQueryCommand(Paggination.Create(200, 1)), caller)).Data;

    private static async Task<IReadOnlyCollection<Guid>> InboxIdsAsync(RbacScenario tree, TestCaller caller) =>
        [.. (await InboxAsync(tree, caller)).Select(item => item.Id)];

    private static Task<NotificationSummary> SummaryAsync(RbacScenario tree, TestCaller caller) =>
        tree.SendAsync(new GetMyNotificationSummaryQuery(), caller);

    private async Task<Guid> RaiseAsync(
        Guid? user,
        Guid? audience,
        Permission? permission = null,
        NotificationImportance importance = NotificationImportance.Normal,
        DateTime? raisedAtUtc = null,
        DateTime? expiresAtUtc = null,
        string kind = Kind)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        string? path = null;

        if (audience is not null)
        {
            path = await scope.ServiceProvider.GetRequiredService<IScopePathResolver>().GetPathAsync(audience.Value);
        }

        UserId? recipient = user is null ? null : new UserId(user.Value);

        var notification = Notification.Raise(
            Guid.CreateVersion7(), kind, recipient, audience, path, permission?.Value,
            [NotificationArgument.Data("Task", "probe"), NotificationArgument.Data("Target", "1")], null, null, null, null,
            importance, raisedAtUtc ?? DateTime.UtcNow, expiresAtUtc);

        scope.ServiceProvider.GetRequiredService<INotificationRepository>().Insert(notification);
        await scope.ServiceProvider.GetRequiredService<INotificationsUnitOfWork>().SaveChangesAsync();

        return notification.Id.Value;
    }

    private async Task RetractAsync(Guid id)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        INotificationRepository repository = scope.ServiceProvider.GetRequiredService<INotificationRepository>();

        repository.Remove((await repository.GetAsync(new NotificationId(id)))!);
        await scope.ServiceProvider.GetRequiredService<INotificationsUnitOfWork>().SaveChangesAsync();
    }

    private Task MarkReadAsync(Guid id, UserId reader) =>
        WithReceiptsAsync(id, notification => notification.MarkRead(reader, DateTime.UtcNow));

    private Task AcknowledgeAsync(Guid id, UserId reader) =>
        WithReceiptsAsync(id, notification => notification.Acknowledge(reader, DateTime.UtcNow));

    private async Task WithReceiptsAsync(Guid id, Func<Notification, ErrorOr<Success>> act)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        Notification notification = (await scope.ServiceProvider.GetRequiredService<INotificationRepository>()
            .GetWithReceiptsAsync(new NotificationId(id)))!;

        Assert.False(act(notification).IsError);
        await scope.ServiceProvider.GetRequiredService<INotificationsUnitOfWork>().SaveChangesAsync();
    }
}
