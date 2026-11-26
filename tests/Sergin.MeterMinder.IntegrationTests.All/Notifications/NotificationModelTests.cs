using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sergin.Administration.Notifications.Application;
using Sergin.Administration.Notifications.Application.Configurations.Notifications;
using Sergin.Administration.Notifications.Domain.Notifications;
using Sergin.Administration.Notifications.Domain.Notifications.Receipts;
using Sergin.Administration.Notifications.Infrastructure.Data;
using Sergin.SharedKernel.Application.Notifications;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.Domain.Users;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Aggregates;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Notifications;

/// <summary>
/// The nt model and the Notification aggregate: the recipient CHECK, the unique source event, the audit and soft-delete
/// columns, no row version, the domain behaviours (idempotent receipts) and a round trip through the repository.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class NotificationModelTests(SerginWebApiFactory<Program> factory)
{
    private static readonly DateTime Now = new(2026, 11, 26, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Model_HasOneRecipientCheck()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        DbContext context = Context(scope);

        PostgresException error = await Assert.ThrowsAsync<PostgresException>(() => InsertAsync(context, Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), null));

        Assert.Equal("23514", error.SqlState);
        Assert.Equal("ck_notification_one_recipient", error.ConstraintName);
    }

    [Fact]
    public void Model_HasNoRowVersion()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IModel model = ModelOf(scope);

        foreach (Type type in new[] { typeof(Notification), typeof(NotificationReceipt) })
        {
            IEntityType entity = Assert.IsAssignableFrom<IEntityType>(model.FindEntityType(type));

            Assert.False(RowVersionColumns.IsVersioned(entity));
            Assert.Null(entity.FindProperty(RowVersionColumns.RowVersion));
        }
    }

    [Fact]
    public void Model_IsAuditedAndSoftDeletable()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IModel model = ModelOf(scope);

        IEntityType notification = Assert.IsAssignableFrom<IEntityType>(model.FindEntityType(typeof(Notification)));
        IEntityType receipt = Assert.IsAssignableFrom<IEntityType>(model.FindEntityType(typeof(NotificationReceipt)));

        Assert.Equal("notification", notification.GetTableName());
        Assert.Equal("notification_receipt", receipt.GetTableName());
        Assert.True(AuditColumns.IsAudited(notification));
        Assert.True(SoftDeleteColumns.IsSoftDeletable(notification));
        Assert.False(ScopeColumns.IsScoped(notification));
        Assert.Equal(["notification_id", "user_id"], receipt.FindPrimaryKey()!.Properties.Select(p => p.GetColumnName()));
    }

    [Fact]
    public async Task Model_SourceEventIdUnique()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        DbContext context = Context(scope);
        var source = Guid.CreateVersion7();

        await InsertAsync(context, Guid.CreateVersion7(), Guid.CreateVersion7(), null, source);

        PostgresException error = await Assert.ThrowsAsync<PostgresException>(
            () => InsertAsync(context, Guid.CreateVersion7(), Guid.CreateVersion7(), null, source));

        Assert.Equal("23505", error.SqlState);
        Assert.Equal("ix_notification_source_event_id", error.ConstraintName);
    }

    [Fact]
    public async Task Model_TwoDirectWrites_WithNoSourceEvent_AreBothAllowed()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        DbContext context = Context(scope);

        await InsertAsync(context, Guid.CreateVersion7(), Guid.CreateVersion7(), null, null);
        await InsertAsync(context, Guid.CreateVersion7(), Guid.CreateVersion7(), null, null);
    }

    [Fact]
    public void MarkRead_Twice_KeepsFirstTimestamp()
    {
        Notification notification = ForUser(Guid.CreateVersion7());
        var reader = new UserId(Guid.CreateVersion7());

        Assert.False(notification.MarkRead(reader, Now).IsError);
        Assert.False(notification.MarkRead(reader, Now.AddHours(1)).IsError);

        NotificationReceipt receipt = Assert.Single(notification.Receipts);
        Assert.Equal(Now, receipt.ReadAtUtc);
        Assert.Null(receipt.AcknowledgedAtUtc);
    }

    [Fact]
    public void Acknowledge_Twice_KeepsFirstTimestamps_AndReads()
    {
        Notification notification = ForUser(Guid.CreateVersion7());
        var reader = new UserId(Guid.CreateVersion7());

        Assert.False(notification.Acknowledge(reader, Now).IsError);
        Assert.False(notification.Acknowledge(reader, Now.AddHours(1)).IsError);

        NotificationReceipt receipt = Assert.Single(notification.Receipts);
        Assert.Equal(Now, receipt.ReadAtUtc);
        Assert.Equal(Now, receipt.AcknowledgedAtUtc);
    }

    [Fact]
    public void Receipts_AreOnePerUser()
    {
        Notification notification = ForUser(Guid.CreateVersion7());

        notification.MarkRead(new UserId(Guid.CreateVersion7()), Now);
        notification.MarkRead(new UserId(Guid.CreateVersion7()), Now);

        Assert.Equal(2, notification.Receipts.Count);
    }

    [Fact]
    public void Raise_Audience_StoresScopePathAndPermission()
    {
        var scope = Guid.CreateVersion7();
        var source = Guid.CreateVersion7();

        var notification = Notification.Raise(
            source, "dm.device.created", null, scope, "a.b", "permission.dm.devices.read",
            [NotificationArgument.Data("DeviceId", "MTR-1")], "dm", "Device", Guid.CreateVersion7(), null,
            NotificationImportance.Important, Now, Now.AddDays(1));

        Assert.Equal(NotificationRecipientKind.Audience, notification.RecipientKind);
        Assert.Equal(scope, notification.AudienceScopeId);
        Assert.Equal("a.b", notification.AudienceScopePath);
        Assert.Equal("permission.dm.devices.read", notification.RequiredPermission);
        Assert.Equal(source, notification.SourceEventId);
        Assert.Equal(Now, notification.RaisedAtUtc);
        Assert.Equal(NotificationImportance.Important, notification.Importance);
        Assert.Equal("Device", notification.SubjectRoot);
        Assert.False(notification.IsMessage);
    }

    [Fact]
    public void Raise_AudienceWithoutPath_Throws() =>
        Assert.Throws<ArgumentException>(() => Raise(null, Guid.CreateVersion7(), null));

    [Fact]
    public void Raise_BothOrNeitherRecipient_Throws()
    {
        Assert.Throws<ArgumentException>(() => Raise(new UserId(Guid.CreateVersion7()), Guid.CreateVersion7(), "a.b"));
        Assert.Throws<ArgumentException>(() => Raise(null, null, null));
    }

    [Fact]
    public void CreateMessage_IsAnAuthoredAudienceNotification()
    {
        var scope = Guid.CreateVersion7();

        var message = Notification.CreateMessage(
            scope, "a.b", new MessageTitle("Maintenance"), new MessageBody("Tonight."), NotificationImportance.Important, null, Now);

        Assert.True(message.IsMessage);
        Assert.Equal(Notification.MessageKind, message.Kind);
        Assert.Equal(NotificationRecipientKind.Audience, message.RecipientKind);
        Assert.Null(message.SourceEventId);
        Assert.Equal(200, MessageTitle.MaxLength);
        Assert.Equal(4000, MessageBody.MaxLength);
    }

    [Fact]
    public async Task Repository_RoundTrips_ArgumentsAndReceipts()
    {
        var recipient = Guid.CreateVersion7();
        var reader = new UserId(recipient);
        var notification = Notification.Raise(
            Guid.CreateVersion7(), "dm.device.created", reader, null, null, null,
            [NotificationArgument.Data("DeviceId", "MTR-1"), NotificationArguments.Text("Status", NotificationTexts.Singular)],
            null, null, null, "/dm/devices", NotificationImportance.Normal, Now, null);

        await using (AsyncServiceScope write = factory.Services.CreateAsyncScope())
        {
            write.ServiceProvider.GetRequiredService<INotificationRepository>().Insert(notification);
            await write.ServiceProvider.GetRequiredService<INotificationsUnitOfWork>().SaveChangesAsync();
        }

        await using (AsyncServiceScope read = factory.Services.CreateAsyncScope())
        {
            INotificationRepository repository = read.ServiceProvider.GetRequiredService<INotificationRepository>();
            Notification loaded = (await repository.GetWithReceiptsAsync(notification.Id))!;

            Assert.Equal(2, loaded.Arguments.Count);
            Assert.Equal("MTR-1", loaded.Arguments[0].Value);
            Assert.True(loaded.Arguments[1].IsText);
            Assert.Equal(reader, loaded.RecipientUserId);
            Assert.Empty(loaded.Receipts);

            loaded.MarkRead(reader, Now);
            await read.ServiceProvider.GetRequiredService<INotificationsUnitOfWork>().SaveChangesAsync();
        }

        await using AsyncServiceScope again = factory.Services.CreateAsyncScope();
        Notification reloaded = (await again.ServiceProvider.GetRequiredService<INotificationRepository>().GetWithReceiptsAsync(notification.Id))!;

        Assert.Equal(Now, Assert.Single(reloaded.Receipts).ReadAtUtc);
    }

    private static Notification ForUser(Guid user) => Raise(new UserId(user), null, null);

    private static Notification Raise(UserId? user, Guid? audienceScope, string? path) => Notification.Raise(
        Guid.CreateVersion7(), "dm.device.created", user, audienceScope, path, null, [], null, null, null, null,
        NotificationImportance.Normal, Now, null);

    private static DbContext Context(IServiceScope scope) =>
        Assert.IsAssignableFrom<DbContext>(scope.ServiceProvider.GetRequiredService<INotificationsDbContext>());

    private static IModel ModelOf(IServiceScope scope) => Context(scope).GetService<IDesignTimeModel>().Model;

    // Raw SQL, so the database's own rules answer, not the domain's.
    private static Task<int> InsertAsync(DbContext context, Guid id, Guid? user, Guid? audienceScope, Guid? source) =>
        context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO nt.notification
                (id, kind, recipient_user_id, audience_scope_id, arguments, importance, raised_at_utc, source_event_id, created_at_utc, created_by)
            VALUES
                ({id}, 'dm.device.created', CAST({user} AS uuid), CAST({audienceScope} AS uuid), '[]'::jsonb, 'Normal', now(), CAST({source} AS uuid), now(), {Guid.CreateVersion7()})
            """);
}
