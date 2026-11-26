using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sergin.Administration.Notifications.Application;
using Sergin.Administration.Notifications.Domain.Notifications;
using Sergin.Administration.Notifications.Infrastructure.Data;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Events;
using Sergin.MeterMinder.IntegrationTests.All.Tasks;
using Sergin.SharedKernel.Application.Commands.Configuration;
using Sergin.SharedKernel.Application.Events.Integration;
using Sergin.SharedKernel.Application.Notifications;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.Domain.Tasks;
using Sergin.SharedKernel.Domain.Users;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Notifications;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Notifications;

/// <summary>
/// The Notifications inbox consumer of <c>sk.notifications.raised.v1</c>, driving the relay by hand: a user recipient
/// stores a row and publishes the signal, an audience stores its scope's path (resolved through SharedKernel's
/// <c>IScopePathResolver</c>), a redelivered message stores one row, a deleted audience scope stores nothing and is not
/// retried, and a finished task run lands as a row for the acting user.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class NotificationConsumerTests(SerginWebApiFactory<Program> factory) : IAsyncLifetime
{
    private const string UnprocessSql = "UPDATE test_events.outbox_messages SET processed_on_utc = NULL;";

    private WebApplicationFactory<Program> eventsFactory = default!;

    private IOutboxRelaySource TestSource =>
        eventsFactory.Services.GetServices<IOutboxRelaySource>().Single(source => source.Schema == TestEventsDbContext.Schema);

    public async Task InitializeAsync()
    {
        eventsFactory = OutboxTestHost.Create(factory, builder => builder.ConfigureServices(services =>
        {
            OutboxTestHost.RemoveRelayService(services);
            services.AddSingleton(ModuleConfigurationSource.FromTypes(typeof(ProbeRootConfiguration)));
        }));
        await OutboxTestHost.ResetSchemaAsync(eventsFactory);
    }

    public async Task DisposeAsync() => await eventsFactory.DisposeAsync();

    [Fact]
    public async Task Consumer_UserRecipient_StoresRow()
    {
        var user = new UserId(Guid.CreateVersion7());
        var subjectId = Guid.CreateVersion7();
        var heard = new List<string>();
        using IDisposable subscription = eventsFactory.Services.GetRequiredService<INotificationSignal>()
            .Subscribe(user, () => { heard.Add("user"); return Task.CompletedTask; });

        Guid eventId = await RaiseAndRelayAsync(
            NotificationRecipient.ForUser(user.Value), new NotificationSubject("pr", "ProbeRoot", subjectId), "/pr/probes/1");

        Notification stored = await SingleBySourceAsync(eventId);

        Assert.Equal(user, stored.RecipientUserId);
        Assert.Null(stored.AudienceScopeId);
        Assert.Null(stored.AudienceScopePath);
        Assert.Equal(ProbeKinds.Happened.Name, stored.Kind);
        Assert.Equal(NotificationImportance.Important, stored.Importance);
        Assert.Equal([NotificationArgument.Data("Name", "MTR-1")], stored.Arguments);
        Assert.Equal(("pr", "ProbeRoot", (Guid?)subjectId), (stored.SubjectSchema, stored.SubjectRoot, stored.SubjectId));
        Assert.Equal("/pr/probes/1", stored.Href);
        Assert.Equal(["user"], heard);
    }

    [Fact]
    public async Task Consumer_AudienceRecipient_StoresScopePath()
    {
        RbacScenario scenario = await RbacScenario.BuildAsync(eventsFactory);
        string? expected;

        using (IServiceScope scope = eventsFactory.Services.CreateScope())
        {
            expected = await scope.ServiceProvider.GetRequiredService<IScopePathResolver>().GetPathAsync(scenario.Feeder1);
        }

        int broadcasts = 0;
        using IDisposable subscription = eventsFactory.Services.GetRequiredService<INotificationSignal>()
            .Subscribe(new UserId(Guid.CreateVersion7()), () => { broadcasts++; return Task.CompletedTask; });

        Guid eventId = await RaiseAndRelayAsync(NotificationRecipient.ForAudience(scenario.Feeder1));

        Notification stored = await SingleBySourceAsync(eventId);

        Assert.NotNull(expected);
        Assert.Equal(scenario.Feeder1, stored.AudienceScopeId);
        Assert.Equal(expected, stored.AudienceScopePath);
        Assert.Contains(".", stored.AudienceScopePath, StringComparison.Ordinal);
        Assert.Null(stored.RecipientUserId);
        Assert.Equal(1, broadcasts);
    }

    [Fact]
    public async Task Consumer_SameEventTwice_OneRow()
    {
        var user = new UserId(Guid.CreateVersion7());
        int heard = 0;
        using IDisposable subscription = eventsFactory.Services.GetRequiredService<INotificationSignal>()
            .Subscribe(user, () => { heard++; return Task.CompletedTask; });

        Guid eventId = await RaiseAndRelayAsync(NotificationRecipient.ForUser(user.Value));

        // The same outbox row delivered again: the inbox skips it before the unique source_event_id is ever reached,
        // so the row is processed with no attempt recorded (a throw on the index would leave an attempt and an error).
        await ExecuteAsync(UnprocessSql);
        Assert.Equal(1, await TestSource.RelayOnceAsync(CancellationToken.None));

        _ = await SingleBySourceAsync(eventId);

        using IServiceScope scope = eventsFactory.Services.CreateScope();
        OutboxMessage row = await OutboxContext(scope).OutboxMessages.AsNoTracking().SingleAsync();

        Assert.NotNull(row.ProcessedOnUtc);
        Assert.Equal(0, row.Attempts);
        Assert.Null(row.Error);
        Assert.Equal(1, heard);
    }

    [Fact]
    public async Task Consumer_UnknownAudienceScope_StoresNothingAndLogs()
    {
        var gone = Guid.CreateVersion7();

        Guid eventId = await RaiseAndRelayAsync(NotificationRecipient.ForAudience(gone));

        using IServiceScope scope = eventsFactory.Services.CreateScope();
        OutboxMessage row = await OutboxContext(scope).OutboxMessages.AsNoTracking().SingleAsync();

        Assert.Empty(await NotificationsOf(scope).Where(n => n.SourceEventId == eventId).ToListAsync());
        Assert.NotNull(row.ProcessedOnUtc);
        Assert.Equal(0, row.Attempts);
    }

    [Fact]
    public async Task TaskRun_EndToEnd_LandsInNt()
    {
        var user = new UserId(Guid.CreateVersion7());
        WebApplicationFactory<Program> host = TaskTestHost.Create(factory);

        try
        {
            await TaskTestHost.ResetSchemaAsync(host);
            Guid runId;

            using (IServiceScope scope = host.Services.CreateScope())
            {
                TasksDbContext context = scope.ServiceProvider.GetRequiredService<TasksDbContext>();
                var definition = new TaskRunDefinition(null, TaskRunTrigger.Manual, user, Guid.CreateVersion7(), "x", "tst.probes.touch", "{}");
                var run = TaskRun.Start(definition, 1, DateTime.UtcNow);
                var item = TaskRunItem.Create(run.Id, Guid.CreateVersion7(), DateTime.UtcNow, "PRB-1");
                item.MarkFailed("Probe.Failed", "boom", DateTime.UtcNow);
                context.TaskRuns.Add(run);
                context.TaskRunItems.Add(item);
                await context.SaveChangesAsync();
                context.ChangeTracker.Clear();
                runId = run.Id;

                await scope.ServiceProvider.GetRequiredService<ITaskStoreResolver>().For(TasksDbContext.Schema)
                    .CompleteRunIfFinishedAsync(run.Id, DateTime.UtcNow, CancellationToken.None);
            }

            await host.Services.GetServices<IOutboxRelaySource>().Single(source => source.Schema == TasksDbContext.Schema)
                .RelayOnceAsync(CancellationToken.None);

            using IServiceScope readScope = host.Services.CreateScope();
            Notification stored = await NotificationsOf(readScope).SingleAsync(n => n.RecipientUserId == user);

            Assert.Equal("sys.task.failed", stored.Kind);
            Assert.NotNull(stored.SourceEventId);
            Assert.NotEqual(Guid.Empty, runId);
        }
        finally
        {
            await host.DisposeAsync();
        }
    }

    private async Task<Guid> RaiseAndRelayAsync(NotificationRecipient recipient, NotificationSubject? subject = null, string? href = null)
    {
        Guid eventId;

        using (IServiceScope scope = eventsFactory.Services.CreateScope())
        {
            TestEventsDbContext context = scope.ServiceProvider.GetRequiredService<TestEventsDbContext>();
            scope.ServiceProvider.GetRequiredService<INotificationOutbox>().Raise(
                context, ProbeKinds.Happened, recipient, [NotificationArgument.Data("Name", "MTR-1")], subject, href);
            await context.SaveChangesAsync();

            OutboxMessage row = await context.OutboxMessages.AsNoTracking().SingleAsync();
            eventId = Assert.IsType<NotificationRaisedIntegrationEvent>(
                eventsFactory.Services.GetRequiredService<IIntegrationEventSerializer>().Deserialize(row.Type, row.Content)).Id;
        }

        Assert.Equal(1, await TestSource.RelayOnceAsync(CancellationToken.None));

        return eventId;
    }

    private async Task<Notification> SingleBySourceAsync(Guid eventId)
    {
        using IServiceScope scope = eventsFactory.Services.CreateScope();

        return await NotificationsOf(scope).SingleAsync(n => n.SourceEventId == eventId);
    }

    private async Task ExecuteAsync(string sql)
    {
        using IServiceScope scope = eventsFactory.Services.CreateScope();
        await OutboxContext(scope).Database.ExecuteSqlRawAsync(sql);
    }

    private static TestEventsDbContext OutboxContext(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<TestEventsDbContext>();

    private static IQueryable<Notification> NotificationsOf(IServiceScope scope) =>
        Assert.IsAssignableFrom<DbContext>(scope.ServiceProvider.GetRequiredService<INotificationsDbContext>())
            .Set<Notification>().AsNoTracking();
}
