using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sergin.SharedKernel.Application.Events.Integration;
using Sergin.SharedKernel.Application.Notifications;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.Domain.Tasks;
using Sergin.SharedKernel.Domain.Users;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Tasks;

/// <summary>
/// <c>EfTaskStore.CompleteRunIfFinishedAsync</c> raises the finished alert in the run's own save: one row for a run a person
/// started and it failed, none for a succeeded cron firing, none while an item is still unfinished.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class TaskNotificationStoreTests(SerginWebApiFactory<Program> factory) : IAsyncLifetime
{
    private const string TouchName = "tst.probes.touch";

    private WebApplicationFactory<Program> host = default!;

    public async Task InitializeAsync()
    {
        host = TaskTestHost.Create(factory);
        await TaskTestHost.ResetSchemaAsync(host);
    }

    public async Task DisposeAsync() => await host.DisposeAsync();

    [Fact]
    public async Task Complete_FailedOneRecordRun_WritesOneRaisedRow()
    {
        var user = new UserId(Guid.CreateVersion7());
        var target = Guid.CreateVersion7();
        using IServiceScope scope = host.Services.CreateScope();
        TasksDbContext context = scope.ServiceProvider.GetRequiredService<TasksDbContext>();
        TaskRun run = await SeedAsync(context, TaskRunTrigger.Manual, user, [(target, "PRB-1", TaskRunItemStatus.Failed)]);

        await CompleteAsync(scope, run);

        NotificationRaisedIntegrationEvent raised = await SingleRaisedAsync(context);

        Assert.Equal("sys.task.failed", raised.Kind);
        Assert.Equal(user.Value, raised.Recipient.UserId);
        Assert.Equal(NotificationImportance.Normal, raised.Importance);
        Assert.Equal(target, raised.Subject?.Id);
        Assert.Equal(TasksDbContext.Schema, raised.Subject?.Schema);
        Assert.Null(raised.Href);
        Assert.Contains(NotificationArgument.Data("Target", "PRB-1"), raised.Arguments);
        Assert.Contains(NotificationArgument.Data("Error", "boom"), raised.Arguments);
        Assert.Contains(NotificationArgument.Data("ErrorCode", "Probe.Failed"), raised.Arguments);
    }

    [Fact]
    public async Task Complete_PartlyFailedManyRecordRun_LinksToTheRun()
    {
        using IServiceScope scope = host.Services.CreateScope();
        TasksDbContext context = scope.ServiceProvider.GetRequiredService<TasksDbContext>();
        TaskRun run = await SeedAsync(
            context,
            TaskRunTrigger.Schedule,
            new UserId(Guid.CreateVersion7()),
            [(Guid.CreateVersion7(), "A", TaskRunItemStatus.Failed), (Guid.CreateVersion7(), "B", TaskRunItemStatus.Succeeded)]);

        await CompleteAsync(scope, run);

        NotificationRaisedIntegrationEvent raised = await SingleRaisedAsync(context);

        Assert.Equal("sys.task.partly-failed", raised.Kind);
        Assert.Null(raised.Subject);
        Assert.Equal($"/sys/tasks/runs?module=tst&run={run.Id}", raised.Href);
        Assert.Contains(NotificationArgument.Data("Target", "2"), raised.Arguments);
    }

    [Fact]
    public async Task Complete_RunWithSkippedRecords_CountsThem()
    {
        using IServiceScope scope = host.Services.CreateScope();
        TasksDbContext context = scope.ServiceProvider.GetRequiredService<TasksDbContext>();
        TaskRun run = await SeedAsync(
            context,
            TaskRunTrigger.Manual,
            new UserId(Guid.CreateVersion7()),
            [
                (Guid.CreateVersion7(), "A", TaskRunItemStatus.Succeeded),
                (Guid.CreateVersion7(), "B", TaskRunItemStatus.Succeeded),
                (Guid.CreateVersion7(), "C", TaskRunItemStatus.Skipped),
            ]);

        await CompleteAsync(scope, run);

        NotificationRaisedIntegrationEvent raised = await SingleRaisedAsync(context);

        Assert.Equal("sys.task.succeeded-skipped", raised.Kind);
        Assert.Contains(NotificationArgument.Data("Target", "3"), raised.Arguments);
        Assert.Contains(NotificationArgument.Data("Skipped", "1"), raised.Arguments);
    }

    [Fact]
    public async Task Complete_CronSucceeded_WritesNoRow()
    {
        using IServiceScope scope = host.Services.CreateScope();
        TasksDbContext context = scope.ServiceProvider.GetRequiredService<TasksDbContext>();
        TaskRun run = await SeedAsync(
            context, TaskRunTrigger.Schedule, new UserId(Guid.CreateVersion7()), [(Guid.CreateVersion7(), "PRB-1", TaskRunItemStatus.Succeeded)]);

        await CompleteAsync(scope, run);

        Assert.Empty(await context.OutboxMessages.AsNoTracking().ToListAsync());
        Assert.Equal(TaskRunStatus.Completed, (await context.TaskRuns.AsNoTracking().SingleAsync()).Status);
    }

    [Fact]
    public async Task Complete_NotYetFinished_WritesNoRow()
    {
        using IServiceScope scope = host.Services.CreateScope();
        TasksDbContext context = scope.ServiceProvider.GetRequiredService<TasksDbContext>();
        TaskRun run = await SeedAsync(
            context, TaskRunTrigger.Manual, new UserId(Guid.CreateVersion7()), [(Guid.CreateVersion7(), "PRB-1", TaskRunItemStatus.Pending)]);

        await CompleteAsync(scope, run);

        Assert.Empty(await context.OutboxMessages.AsNoTracking().ToListAsync());
        Assert.Equal(TaskRunStatus.Running, (await context.TaskRuns.AsNoTracking().SingleAsync()).Status);
    }

    private static Task CompleteAsync(IServiceScope scope, TaskRun run) =>
        scope.ServiceProvider.GetRequiredService<ITaskStoreResolver>().For(TasksDbContext.Schema)
            .CompleteRunIfFinishedAsync(run.Id, DateTime.UtcNow, CancellationToken.None);

    private async Task<NotificationRaisedIntegrationEvent> SingleRaisedAsync(TasksDbContext context)
    {
        OutboxMessage row = Assert.Single(await context.OutboxMessages.AsNoTracking().ToListAsync());

        return Assert.IsType<NotificationRaisedIntegrationEvent>(
            host.Services.GetRequiredService<IIntegrationEventSerializer>().Deserialize(row.Type, row.Content));
    }

    private static async Task<TaskRun> SeedAsync(
        TasksDbContext context, TaskRunTrigger trigger, UserId user, (Guid Target, string Label, TaskRunItemStatus Status)[] items)
    {
        var definition = new TaskRunDefinition(null, trigger, user, Guid.CreateVersion7(), "x", TouchName, "{}");
        var run = TaskRun.Start(definition, items.Length, DateTime.UtcNow);
        context.TaskRuns.Add(run);

        foreach ((Guid target, string label, TaskRunItemStatus status) in items)
        {
            var item = TaskRunItem.Create(run.Id, target, DateTime.UtcNow, label);

            switch (status)
            {
                case TaskRunItemStatus.Succeeded:
                    item.MarkSucceeded(DateTime.UtcNow);
                    break;
                case TaskRunItemStatus.Failed:
                    item.MarkFailed("Probe.Failed", "boom", DateTime.UtcNow);
                    break;
                case TaskRunItemStatus.Skipped:
                    item.MarkSkipped("Tasks.AlreadyRunningOnRecord", "Skipped.", DateTime.UtcNow);
                    break;
                default:
                    break;
            }

            context.TaskRunItems.Add(item);
        }

        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        return run;
    }
}
