using System.Data.Common;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sergin.Administration.Notifications.Application.Contracts;
using Sergin.Administration.Notifications.Notifications;
using Sergin.Administration.Notifications.Application;
using Sergin.Administration.Notifications.Domain.Notifications;
using Sergin.Administration.Notifications.Infrastructure.Notifications;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.Domain.Users;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Notifications;

/// <summary>
/// Retention: <see cref="NotificationPurger"/> hard-deletes older-than-retention rows (an expired one within retention is kept), receipts with them
/// through the foreign key's cascade, and keeps recent ones and an unacknowledged Important audience notification.
/// Rows are addressed to a random user or to a scope of the test's own tree (the binding rule in
/// <see cref="NotificationReachTests"/>), and every assertion is by id, since the purge sweeps the shared table.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class NotificationPurgeTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task Purge_KeepsExpiredWithinRetention_HiddenFromInbox()
    {
        var reader = Guid.CreateVersion7();
        Guid expired = await RaiseAsync(DateTime.UtcNow.AddHours(-2), reader, expiresAtUtc: DateTime.UtcNow.AddMinutes(-1));

        await PurgeAsync();

        Assert.True(await ExistsAsync(expired));
        Assert.False(await VisibleInInboxAsync(expired, reader));
    }

    [Fact]
    public async Task Purge_RemovesExpiredOlderThanRetention()
    {
        Guid expired = await RaiseAsync(DateTime.UtcNow.AddDays(-91), expiresAtUtc: DateTime.UtcNow.AddDays(-90));

        await PurgeAsync();

        Assert.False(await ExistsAsync(expired));
    }

    [Fact]
    public async Task Purge_RemovesOlderThanRetention_WithReceipts()
    {
        var reader = Guid.CreateVersion7();
        Guid old = await RaiseAsync(DateTime.UtcNow.AddDays(-91), reader);
        await MarkReadAsync(old, reader);
        Assert.Equal(1, await ReceiptCountAsync(old));

        await PurgeAsync();

        Assert.False(await ExistsAsync(old));
        Assert.Equal(0, await ReceiptCountAsync(old));
    }

    [Fact]
    public async Task Purge_RemovesRetractedOlderThanRetention_KeepsRetractedRecent()
    {
        Guid oldRetracted = await RaiseAsync(DateTime.UtcNow.AddDays(-91));
        Guid recentRetracted = await RaiseAsync(DateTime.UtcNow.AddDays(-1));
        await RetractAsync(oldRetracted);
        await RetractAsync(recentRetracted);

        await PurgeAsync();

        Assert.False(await ExistsAsync(oldRetracted));
        Assert.True(await ExistsAsync(recentRetracted));
    }

    [Fact]
    public async Task Purge_KeepsRecent()
    {
        var reader = Guid.CreateVersion7();
        Guid recent = await RaiseAsync(DateTime.UtcNow.AddDays(-89), reader);
        await MarkReadAsync(recent, reader);

        await PurgeAsync();

        Assert.True(await ExistsAsync(recent));
        Assert.Equal(1, await ReceiptCountAsync(recent));
    }

    [Fact]
    public async Task Purge_OldUnacknowledgedImportantAudience_Purged()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Guid pending = await RaiseAsync(DateTime.UtcNow.AddDays(-91), audience: tree.North, importance: NotificationImportance.Important);
        Guid recent = await RaiseAsync(DateTime.UtcNow.AddDays(-1), audience: tree.North, importance: NotificationImportance.Important);

        await PurgeAsync();

        Assert.False(await ExistsAsync(pending));
        Assert.True(await ExistsAsync(recent));
    }

    [Fact]
    public async Task PurgeService_PassThrowingCancellation_KeepsRunning()
    {
        ServiceCollection services = new();
        services.AddScoped<NotificationPurger>(_ => throw new OperationCanceledException("provider timeout"));
        await using ServiceProvider provider = services.BuildServiceProvider();
        using NotificationPurgeService service = new(
            provider,
            Options.Create(new NotificationOptions { PurgeInterval = TimeSpan.FromSeconds(1) }),
            NullLogger<NotificationPurgeService>.Instance);

        await service.StartAsync(CancellationToken.None);
        await Task.Delay(TimeSpan.FromSeconds(2.5));

        Assert.False(service.ExecuteTask!.IsCompleted);

        await service.StopAsync(CancellationToken.None);
    }

    private async Task PurgeAsync()
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<NotificationPurger>().PurgeAsync();
    }

    private async Task<Guid> RaiseAsync(
        DateTime raisedAtUtc,
        Guid? user = null,
        Guid? audience = null,
        NotificationImportance importance = NotificationImportance.Normal,
        DateTime? expiresAtUtc = null)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        string? path = null;

        if (audience is not null)
        {
            path = await scope.ServiceProvider.GetRequiredService<IScopePathResolver>().GetPathAsync(audience.Value);
        }
        else
        {
            user ??= Guid.CreateVersion7();
        }

        var notification = Notification.Raise(
            Guid.CreateVersion7(), "sys.task.succeeded", user is null ? null : new UserId(user.Value), audience, path, null,
            [NotificationArgument.Data("Task", "probe")], null, null, null, null, importance, raisedAtUtc, expiresAtUtc);

        scope.ServiceProvider.GetRequiredService<INotificationRepository>().Insert(notification);
        await scope.ServiceProvider.GetRequiredService<INotificationsUnitOfWork>().SaveChangesAsync();

        return notification.Id.Value;
    }

    private Task MarkReadAsync(Guid id, Guid reader) =>
        WithReceiptsAsync(id, notification => notification.MarkRead(new UserId(reader), DateTime.UtcNow));

    private Task AcknowledgeAsync(Guid id, Guid reader) =>
        WithReceiptsAsync(id, notification => notification.Acknowledge(new UserId(reader), DateTime.UtcNow));

    private async Task WithReceiptsAsync(Guid id, Func<Notification, ErrorOr.ErrorOr<ErrorOr.Success>> act)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        Notification notification = (await scope.ServiceProvider.GetRequiredService<INotificationRepository>()
            .GetWithReceiptsAsync(new NotificationId(id)))!;

        Assert.False(act(notification).IsError);
        await scope.ServiceProvider.GetRequiredService<INotificationsUnitOfWork>().SaveChangesAsync();
    }

    private async Task RetractAsync(Guid id)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        INotificationRepository repository = scope.ServiceProvider.GetRequiredService<INotificationRepository>();

        repository.Remove((await repository.GetAsync(new NotificationId(id)))!);
        await scope.ServiceProvider.GetRequiredService<INotificationsUnitOfWork>().SaveChangesAsync();
    }

    private async Task<bool> ExistsAsync(Guid id)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        await using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return await connection.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM nt.notification WHERE id = @Id);", new { Id = id });
    }

    // The read-time rule the inbox applies (NotificationVisibilitySql.Live), for a notification addressed to the reader.
    private async Task<bool> VisibleInInboxAsync(Guid id, Guid reader)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        await using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return await connection.ExecuteScalarAsync<bool>(
            """
            SELECT EXISTS (SELECT 1 FROM nt.notification n
                           WHERE n.id = @Id AND n.recipient_user_id = @Reader AND n.deleted_at_utc IS NULL
                             AND (n.expires_at_utc IS NULL OR n.expires_at_utc > now()));
            """,
            new { Id = id, Reader = reader });
    }

    private async Task<int> ReceiptCountAsync(Guid id)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        await using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return await connection.ExecuteScalarAsync<int>("SELECT count(*) FROM nt.notification_receipt WHERE notification_id = @Id;", new { Id = id });
    }
}
