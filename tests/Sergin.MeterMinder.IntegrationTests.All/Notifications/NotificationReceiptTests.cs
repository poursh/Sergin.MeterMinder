using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.Administration.Notifications.Application;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.Acknowledge;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.GetMine;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.GetSummary;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.MarkAllRead;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.MarkRead;
using Sergin.Administration.Notifications.Domain.Notifications;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.Domain.Users;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Notifications;

/// <summary>
/// Spec section 6: the receipts commands act on the caller's own state only, and only on notifications the caller can
/// see. Every audience notification is raised inside the test's own <see cref="RbacScenario"/> tree, never to the real
/// Root (see the binding rule on <see cref="NotificationReachTests"/>).
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class NotificationReceiptTests(SerginWebApiFactory<Program> factory)
{
    private const string Kind = "sys.task.succeeded";

    [Fact]
    public async Task MarkRead_DecrementsUnread()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        Guid first = await RaiseAsync(reader.Id.Value, null);
        await RaiseAsync(reader.Id.Value, null);

        await tree.SendAsync(new MarkNotificationsReadCommand([new NotificationId(first)]), reader);

        Assert.Equal(1, (await SummaryAsync(tree, reader)).UnreadCount);
        Assert.True((await InboxAsync(tree, reader)).Single(item => item.Id == first).IsRead);
    }

    [Fact]
    public async Task MarkRead_IsPerUser()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller a = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        TestCaller b = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        Guid id = await RaiseAsync(null, tree.North);

        await tree.SendAsync(new MarkNotificationsReadCommand([new NotificationId(id)]), a);

        Assert.Equal(0, (await SummaryAsync(tree, a)).UnreadCount);
        Assert.Equal(1, (await SummaryAsync(tree, b)).UnreadCount);
        Assert.False((await InboxAsync(tree, b)).Single(item => item.Id == id).IsRead);
    }

    [Fact]
    public async Task MarkRead_OutOfReach_NotFound_AndNothingSaved()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller north = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        Guid mine = await RaiseAsync(north.Id.Value, null);
        Guid south = await RaiseAsync(null, tree.South);

        ErrorOr<Success> result = await tree.TrySendAsync(
            new MarkNotificationsReadCommand([new NotificationId(mine), new NotificationId(south)]), north);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
        Assert.Equal(1, (await SummaryAsync(tree, north)).UnreadCount);
    }

    [Fact]
    public async Task MarkRead_NoIds_IsAValidationError()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        ErrorOr<Success> result = await tree.TrySendAsync(new MarkNotificationsReadCommand([]), reader);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal(nameof(MarkNotificationsReadCommand.Ids), result.FirstError.Code);
    }

    [Fact]
    public async Task MarkAllRead_OnlyVisible()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller north = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        TestCaller south = await tree.CreateGrantedCallerAsync(tree.South, RbacScenario.Read);
        await RaiseAsync(north.Id.Value, null);
        await RaiseAsync(null, tree.North);
        Guid southOnly = await RaiseAsync(null, tree.South);

        await tree.SendAsync(new MarkAllNotificationsReadCommand(), north);

        Assert.Equal(0, (await SummaryAsync(tree, north)).UnreadCount);

        // The South row was out of the caller's reach: it has no receipt for them, and South still sees it unread.
        Assert.Equal(0, await ReceiptCountAsync(southOnly, north.Id));
        Assert.Equal(1, (await SummaryAsync(tree, south)).UnreadCount);
    }

    [Fact]
    public async Task Acknowledge_ClearsBanner_ShowsNext()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        DateTime now = DateTime.UtcNow;
        Guid older = await RaiseAsync(null, tree.North, NotificationImportance.Important, now.AddHours(-2));
        Guid newer = await RaiseAsync(null, tree.North, NotificationImportance.Important, now.AddHours(-1));
        Assert.Equal(older, (await SummaryAsync(tree, reader)).Banner?.Id);

        await tree.SendAsync(new AcknowledgeNotificationCommand(new NotificationId(older)), reader);

        NotificationSummary summary = await SummaryAsync(tree, reader);
        Assert.Equal(newer, summary.Banner?.Id);
        Assert.Equal(1, summary.UnreadCount);

        await tree.SendAsync(new AcknowledgeNotificationCommand(new NotificationId(newer)), reader);

        Assert.Null((await SummaryAsync(tree, reader)).Banner);
    }

    [Fact]
    public async Task Acknowledge_OutOfReach_NotFound()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller north = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        Guid south = await RaiseAsync(null, tree.South, NotificationImportance.Important);

        ErrorOr<Success> result = await tree.TrySendAsync(new AcknowledgeNotificationCommand(new NotificationId(south)), north);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
        Assert.Equal(0, await ReceiptCountAsync(south, north.Id));
    }

    [Fact]
    public async Task Acknowledge_Retracted_NotFound()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller north = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        Guid id = await RaiseAsync(null, tree.North, NotificationImportance.Important);
        await RetractAsync(id);

        ErrorOr<Success> result = await tree.TrySendAsync(new AcknowledgeNotificationCommand(new NotificationId(id)), north);

        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
    }

    [Fact]
    public async Task Acknowledge_Unknown_NotFound()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller north = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        ErrorOr<Success> result = await tree.TrySendAsync(new AcknowledgeNotificationCommand(new NotificationId(Guid.CreateVersion7())), north);

        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
    }

    [Fact]
    public async Task Acknowledge_Twice_Succeeds()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        Guid id = await RaiseAsync(null, tree.North, NotificationImportance.Important);

        await tree.SendAsync(new AcknowledgeNotificationCommand(new NotificationId(id)), reader);
        await tree.SendAsync(new AcknowledgeNotificationCommand(new NotificationId(id)), reader);
        await tree.SendAsync(new MarkNotificationsReadCommand([new NotificationId(id)]), reader);

        Assert.Equal(1, await ReceiptCountAsync(id, reader.Id));
        Assert.Null((await SummaryAsync(tree, reader)).Banner);
    }

    [Fact]
    public async Task Acknowledge_Concurrent_BothSucceed_OneReceipt()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        for (int round = 0; round < 5; round++)
        {
            Guid id = await RaiseAsync(reader.Id.Value, null, NotificationImportance.Important);
            var command = new AcknowledgeNotificationCommand(new NotificationId(id));

            ErrorOr<Success>[] results = await Task.WhenAll(
                Enumerable.Range(0, 4).Select(_ => Task.Run(() => tree.TrySendAsync(command, reader))));

            Assert.All(results, result => Assert.False(result.IsError, result.IsError ? result.FirstError.Description : string.Empty));
            Assert.Equal(1, await ReceiptCountAsync(id, reader.Id));
        }

        Assert.Null((await SummaryAsync(tree, reader)).Banner);
    }

    [Fact]
    public async Task MarkRead_Concurrent_BothSucceed_OneReceipt()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        Guid id = await RaiseAsync(reader.Id.Value, null);

        ErrorOr<Success>[] results = await Task.WhenAll(
            Task.Run(() => tree.TrySendAsync(new MarkNotificationsReadCommand([new NotificationId(id)]), reader)),
            Task.Run(() => tree.TrySendAsync(new MarkAllNotificationsReadCommand(), reader)),
            Task.Run(() => tree.TrySendAsync(new MarkNotificationsReadCommand([new NotificationId(id)]), reader)));

        Assert.All(results, result => Assert.False(result.IsError));
        Assert.Equal(1, await ReceiptCountAsync(id, reader.Id));
        Assert.Equal(0, (await SummaryAsync(tree, reader)).UnreadCount);
    }

    [Fact]
    public async Task Acknowledge_NotImportant_NotFound_AndNothingSaved()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        Guid id = await RaiseAsync(reader.Id.Value, null);

        ErrorOr<Success> result = await tree.TrySendAsync(new AcknowledgeNotificationCommand(new NotificationId(id)), reader);

        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
        Assert.Equal(0, await ReceiptCountAsync(id, reader.Id));
    }

    [Fact]
    public async Task Acknowledge_ImportantOutOfBannerReach_NotFound()
    {
        // An administrator granted above the audience sees a regional message in the inbox but is not asked to
        // acknowledge it (spec section 5, the banner reach), so there is nothing to acknowledge.
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller admin = await tree.CreateGrantedCallerAsync(tree.Company, RbacScenario.Read);
        Guid id = await RaiseAsync(null, tree.North, NotificationImportance.Important);

        ErrorOr<Success> result = await tree.TrySendAsync(new AcknowledgeNotificationCommand(new NotificationId(id)), admin);

        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
        Assert.Equal(0, await ReceiptCountAsync(id, admin.Id));
        Assert.False((await InboxAsync(tree, admin)).Single(item => item.Id == id).IsRead);
    }

    [Fact]
    public async Task MarkRead_MoreThanTheCap_IsAValidationError()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        NotificationId[] ids = [.. Enumerable.Range(0, 101).Select(_ => new NotificationId(Guid.CreateVersion7()))];

        ErrorOr<Success> result = await tree.TrySendAsync(new MarkNotificationsReadCommand(ids), reader);

        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal(nameof(MarkNotificationsReadCommand.Ids), result.FirstError.Code);
    }

    [Fact]
    public async Task Receipts_SystemIdentity_NothingToMark()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestSystemCaller system = new();

        Assert.False((await tree.TrySendAsync(new MarkAllNotificationsReadCommand(), system)).IsError);
        Assert.True((await tree.TrySendAsync(
            new AcknowledgeNotificationCommand(new NotificationId(Guid.CreateVersion7())), system)).IsError);
    }

    private static async Task<IReadOnlyCollection<InboxItem>> InboxAsync(RbacScenario tree, TestCaller caller) =>
        (await tree.SendAsync(new GetMyInboxQueryCommand(Paggination.Create(200, 1)), caller)).Data;

    private static Task<NotificationSummary> SummaryAsync(RbacScenario tree, TestCaller caller) =>
        tree.SendAsync(new GetMyNotificationSummaryQuery(), caller);

    private async Task<Guid> RaiseAsync(
        Guid? user,
        Guid? audience,
        NotificationImportance importance = NotificationImportance.Normal,
        DateTime? raisedAtUtc = null)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        string? path = null;

        if (audience is not null)
        {
            path = await scope.ServiceProvider.GetRequiredService<IScopePathResolver>().GetPathAsync(audience.Value);
        }

        UserId? recipient = user is null ? null : new UserId(user.Value);

        var notification = Notification.Raise(
            Guid.CreateVersion7(), Kind, recipient, audience, path, null,
            [NotificationArgument.Data("Task", "probe"), NotificationArgument.Data("Target", "1")], null, null, null, null,
            importance, raisedAtUtc ?? DateTime.UtcNow, null);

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

    private async Task<int> ReceiptCountAsync(Guid id, UserId user)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        Notification notification = (await scope.ServiceProvider.GetRequiredService<INotificationRepository>()
            .GetWithReceiptsAsync(new NotificationId(id)))!;

        return notification.Receipts.Count(receipt => receipt.UserId == user);
    }
}
