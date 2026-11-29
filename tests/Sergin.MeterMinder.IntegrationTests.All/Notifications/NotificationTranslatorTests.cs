using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Sergin.Administration.Notifications.Application.Configurations.Notifications;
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
/// Spec sections 1 and 9: a module with an aggregate raises a notification through a translator, and it is checked
/// against the catalogue at raise time exactly like <c>INotificationOutbox.Raise</c>: the row rides the aggregate's save
/// (and its rollback), a kind of another module (the test-only <c>pr</c> probe) raises one, and an undeclared kind, an
/// authored kind (an administrator message) or a missing placeholder argument throws in the save, which keeps nothing.
/// Every notification is to one random user, never to an audience.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class NotificationTranslatorTests(SerginWebApiFactory<Program> factory) : IAsyncLifetime
{
    private const string EventName = "sk.notifications.raised.v1";

    private WebApplicationFactory<Program> eventsFactory = default!;

    public async Task InitializeAsync()
    {
        eventsFactory = OutboxTestHost.Create(factory, builder => builder.ConfigureServices(services =>
        {
            OutboxTestHost.RemoveRelayService(services);
            services.AddSingleton(ModuleConfigurationSource.FromTypes(typeof(ProbeRootConfiguration)));
            services.AddTransient<IIntegrationEventTranslator<TestAggregateCreated>, ProbeNotificationTranslator>();
        }));
        await OutboxTestHost.ResetSchemaAsync(eventsFactory);
    }

    public async Task DisposeAsync() => await eventsFactory.DisposeAsync();

    [Fact]
    public async Task Translator_RowRidesTheAggregatesSave()
    {
        using IServiceScope scope = eventsFactory.Services.CreateScope();
        TestEventsDbContext context = scope.ServiceProvider.GetRequiredService<TestEventsDbContext>();

        context.Aggregates.Add(TestAggregate.Create(ProbeNotificationTranslator.Declared));
        await context.SaveChangesAsync();

        OutboxMessage row = Assert.Single(await context.OutboxMessages.AsNoTracking().Where(message => message.Type == EventName).ToListAsync());
        NotificationRaisedIntegrationEvent raised = Assert.IsType<NotificationRaisedIntegrationEvent>(
            eventsFactory.Services.GetRequiredService<IIntegrationEventSerializer>().Deserialize(row.Type, row.Content));
        Assert.Equal(ProbeKinds.Happened.Name, raised.Kind);
    }

    [Fact]
    public async Task Translator_RolledBack_LeavesNoRow()
    {
        using IServiceScope scope = eventsFactory.Services.CreateScope();
        TestEventsDbContext context = scope.ServiceProvider.GetRequiredService<TestEventsDbContext>();

        await using (IDbContextTransaction transaction = await context.Database.BeginTransactionAsync())
        {
            context.Aggregates.Add(TestAggregate.Create(ProbeNotificationTranslator.Declared));
            await context.SaveChangesAsync();
            await transaction.RollbackAsync();
        }

        Assert.Empty(await context.OutboxMessages.AsNoTracking().ToListAsync());
        Assert.Empty(await context.Aggregates.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData(ProbeNotificationTranslator.Undeclared, "pr.x.y")]
    [InlineData(ProbeNotificationTranslator.MissingArgument, "Name")]
    [InlineData(ProbeNotificationTranslator.Authored, "nt.message.sent")]
    public async Task Translator_Refused_ThrowsInTheSave_AndKeepsNothing(string name, string named)
    {
        using IServiceScope scope = eventsFactory.Services.CreateScope();
        TestEventsDbContext context = scope.ServiceProvider.GetRequiredService<TestEventsDbContext>();

        context.Aggregates.Add(TestAggregate.Create(name));
        InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync());

        Assert.Contains(named, exception.Message, StringComparison.Ordinal);

        using IServiceScope fresh = eventsFactory.Services.CreateScope();
        TestEventsDbContext again = fresh.ServiceProvider.GetRequiredService<TestEventsDbContext>();
        Assert.Empty(await again.OutboxMessages.AsNoTracking().ToListAsync());
        Assert.Empty(await again.Aggregates.AsNoTracking().ToListAsync());
    }

    [Fact]
    public void Outbox_MissingArgument_Throws()
    {
        using IServiceScope scope = eventsFactory.Services.CreateScope();
        TestEventsDbContext context = scope.ServiceProvider.GetRequiredService<TestEventsDbContext>();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<INotificationOutbox>()
                .Raise(context, ProbeKinds.Happened, NotificationRecipient.ForUser(Guid.CreateVersion7()), []));

        Assert.Contains("Name", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Outbox_AuthoredKind_Throws()
    {
        using IServiceScope scope = eventsFactory.Services.CreateScope();
        TestEventsDbContext context = scope.ServiceProvider.GetRequiredService<TestEventsDbContext>();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<INotificationOutbox>()
                .Raise(context, MessageNotifications.Message, NotificationRecipient.ForUser(Guid.CreateVersion7()), []));

        Assert.Contains(MessageNotifications.Message.Name, exception.Message, StringComparison.Ordinal);
    }

    /// <summary>A producer's translator: the aggregate's name picks what it raises, to one random user.</summary>
    private sealed class ProbeNotificationTranslator : IIntegrationEventTranslator<TestAggregateCreated>
    {
        public const string Declared = "declared";
        public const string Undeclared = "undeclared";
        public const string MissingArgument = "missing-argument";
        public const string Authored = "authored";

        public IIntegrationEvent Translate(TestAggregateCreated domainEvent)
        {
            (string kind, IReadOnlyList<NotificationArgument> arguments) = domainEvent.Name switch
            {
                Undeclared => ("pr.x.y", (IReadOnlyList<NotificationArgument>)[]),
                MissingArgument => (ProbeKinds.Happened.Name, []),
                Authored => (MessageNotifications.Message.Name, []),
                _ => (ProbeKinds.Happened.Name, [NotificationArgument.Data("Name", domainEvent.Name)]),
            };

            return new NotificationRaisedIntegrationEvent(
                Guid.CreateVersion7(),
                domainEvent.OccurredOnUtc,
                kind,
                NotificationRecipient.ForUser(Guid.CreateVersion7()),
                arguments,
                null,
                null,
                NotificationImportance.Normal,
                null);
        }
    }
}
