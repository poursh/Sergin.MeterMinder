using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.IntegrationTests.All.Events;
using Sergin.SharedKernel.Application.Commands.Configuration;
using Sergin.SharedKernel.Application.Events.Integration;
using Sergin.SharedKernel.Application.Notifications;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Notifications;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Notifications;

/// <summary>
/// <c>INotificationOutbox</c> over the outbox test context: the row rides the caller's save, a rolled-back save leaves
/// none, a kind the catalogue does not know is refused, and the raised event and its recipient round-trip through the
/// outbox's serializer. The probe kind is made known to the host through a test-registered configuration source.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class NotificationOutboxTests(SerginWebApiFactory<Program> factory) : IAsyncLifetime
{
    private const string EventName = "sk.notifications.raised.v1";

    private WebApplicationFactory<Program> eventsFactory = default!;

    public async Task InitializeAsync()
    {
        eventsFactory = OutboxTestHost.Create(factory, builder => builder.ConfigureServices(services =>
        {
            OutboxTestHost.RemoveRelayService(services);
            services.AddSingleton(ModuleConfigurationSource.FromTypes(typeof(ProbeRootConfiguration)));
        }));
        await OutboxTestHost.ResetSchemaAsync(eventsFactory);
    }

    public async Task DisposeAsync()
    {
        await eventsFactory.DisposeAsync();
    }

    [Fact]
    public async Task Raise_RowRidesTheCallersSave()
    {
        using IServiceScope scope = eventsFactory.Services.CreateScope();
        TestEventsDbContext context = scope.ServiceProvider.GetRequiredService<TestEventsDbContext>();

        Raise(scope, context);

        Assert.Empty(await context.OutboxMessages.AsNoTracking().ToListAsync());

        await context.SaveChangesAsync();

        OutboxMessage row = Assert.Single(await context.OutboxMessages.AsNoTracking().ToListAsync());
        Assert.Equal(EventName, row.Type);
    }

    [Fact]
    public async Task Raise_RolledBack_LeavesNoRow()
    {
        using IServiceScope scope = eventsFactory.Services.CreateScope();
        TestEventsDbContext context = scope.ServiceProvider.GetRequiredService<TestEventsDbContext>();

        await using (IDbContextTransaction transaction = await context.Database.BeginTransactionAsync())
        {
            Raise(scope, context);
            await context.SaveChangesAsync();
            await transaction.RollbackAsync();
        }

        Assert.Empty(await context.OutboxMessages.AsNoTracking().ToListAsync());
    }

    [Fact]
    public void Raise_UndeclaredKind_Throws()
    {
        using IServiceScope scope = eventsFactory.Services.CreateScope();
        TestEventsDbContext context = scope.ServiceProvider.GetRequiredService<TestEventsDbContext>();
        var undeclared = NotificationKind.Create("pr.x.y", ProbeTexts.HappenedTitle);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<INotificationOutbox>()
                .Raise(context, undeclared, NotificationRecipient.ForUser(Guid.CreateVersion7()), []));

        Assert.Contains("pr.x.y", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Event_RoundTripsThroughSerializer()
    {
        using IServiceScope scope = eventsFactory.Services.CreateScope();
        TestEventsDbContext context = scope.ServiceProvider.GetRequiredService<TestEventsDbContext>();

        var scopeId = Guid.CreateVersion7();
        var subjectId = Guid.CreateVersion7();
        scope.ServiceProvider.GetRequiredService<INotificationOutbox>().Raise(
            context,
            ProbeKinds.Happened,
            NotificationRecipient.ForAudience(scopeId),
            [NotificationArgument.Data("Name", "MTR-1"), NotificationArguments.Text("State", ProbeTexts.HappenedTitle)],
            new NotificationSubject("pr", "ProbeRoot", subjectId),
            "/pr/probes/1");
        await context.SaveChangesAsync();

        OutboxMessage row = Assert.Single(await context.OutboxMessages.AsNoTracking().ToListAsync());
        IIntegrationEventSerializer serializer = eventsFactory.Services.GetRequiredService<IIntegrationEventSerializer>();
        NotificationRaisedIntegrationEvent raised = Assert.IsType<NotificationRaisedIntegrationEvent>(serializer.Deserialize(row.Type, row.Content));

        Assert.Equal(ProbeKinds.Happened.Name, raised.Kind);
        Assert.Equal(NotificationImportance.Important, raised.Importance);
        Assert.Equal(new NotificationRecipient(null, scopeId, null), raised.Recipient);
        Assert.Equal(
            [NotificationArgument.Data("Name", "MTR-1"), NotificationArguments.Text("State", ProbeTexts.HappenedTitle)],
            raised.Arguments);
        Assert.Equal(new NotificationSubject("pr", "ProbeRoot", subjectId), raised.Subject);
        Assert.Equal("/pr/probes/1", raised.Href);
    }

    [Fact]
    public async Task Event_ExplicitImportanceAndExpiry_OverrideTheKindDefaults()
    {
        using IServiceScope scope = eventsFactory.Services.CreateScope();
        TestEventsDbContext context = scope.ServiceProvider.GetRequiredService<TestEventsDbContext>();
        var expires = new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        scope.ServiceProvider.GetRequiredService<INotificationOutbox>().Raise(
            context,
            ProbeKinds.Happened,
            NotificationRecipient.ForUser(Guid.CreateVersion7()),
            [NotificationArgument.Data("Name", "MTR-1")],
            importance: NotificationImportance.Normal,
            expiresAtUtc: expires);
        await context.SaveChangesAsync();

        OutboxMessage row = Assert.Single(await context.OutboxMessages.AsNoTracking().ToListAsync());
        IIntegrationEventSerializer serializer = eventsFactory.Services.GetRequiredService<IIntegrationEventSerializer>();
        NotificationRaisedIntegrationEvent raised = Assert.IsType<NotificationRaisedIntegrationEvent>(serializer.Deserialize(row.Type, row.Content));

        Assert.Equal(NotificationImportance.Important, ProbeKinds.Happened.Importance);
        Assert.Equal(NotificationImportance.Normal, raised.Importance);
        Assert.Equal(expires, raised.ExpiresAtUtc);
    }

    [Fact]
    public void Recipient_RefusesBothOrNeither()
    {
        Assert.Throws<ArgumentException>(() => new NotificationRecipient(null, null, null));
        Assert.Throws<ArgumentException>(() => new NotificationRecipient(Guid.CreateVersion7(), Guid.CreateVersion7(), null));
    }

    private static void Raise(IServiceScope scope, TestEventsDbContext context) =>
        scope.ServiceProvider.GetRequiredService<INotificationOutbox>().Raise(
            context,
            ProbeKinds.Happened,
            NotificationRecipient.ForUser(Guid.CreateVersion7()),
            [NotificationArgument.Data("Name", "MTR-1")]);
}
