using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Domain.Tasks;
using Sergin.SharedKernel.Domain.Users;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Tasks;

/// <summary>
/// The store's half of "one unfinished run per record": which records are busy, the unique index that refuses a second
/// unfinished item, and a skipped item counting as finished.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class ExclusiveRunStoreTests(SerginWebApiFactory<Program> factory) : IAsyncLifetime
{
    private const string Key = "tst.probes.exclusive";
    private static readonly DateTime now = new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);

    private WebApplicationFactory<Program> host = default!;

    public async Task InitializeAsync()
    {
        host = TaskTestHost.Create(factory);
        await TaskTestHost.ResetSchemaAsync(host);
    }

    public async Task DisposeAsync() => await host.DisposeAsync();

    [Theory]
    [InlineData(TaskRunItemStatus.Pending, true)]
    [InlineData(TaskRunItemStatus.Running, true)]
    [InlineData(TaskRunItemStatus.Retrying, true)]
    [InlineData(TaskRunItemStatus.Succeeded, false)]
    [InlineData(TaskRunItemStatus.Failed, false)]
    [InlineData(TaskRunItemStatus.Cancelled, false)]
    [InlineData(TaskRunItemStatus.Skipped, false)]
    public async Task ListBusyTargets_AnswersUnfinishedItemsOnly(TaskRunItemStatus status, bool busy)
    {
        var target = Guid.CreateVersion7();
        await SeedAsync((target, Key, status));

        IReadOnlyCollection<Guid> expected = busy ? [target] : [];
        Assert.Equal(expected, await BusyAsync(target));
    }

    [Fact]
    public async Task ListBusyTargets_IgnoresAnotherKey_NoKey_AndRecordsNotAskedFor()
    {
        var other = Guid.CreateVersion7();
        var unkeyed = Guid.CreateVersion7();
        var unasked = Guid.CreateVersion7();
        await SeedAsync((other, "tst.probes.another", TaskRunItemStatus.Pending));
        await SeedAsync((unkeyed, null, TaskRunItemStatus.Pending));
        await SeedAsync((unasked, Key, TaskRunItemStatus.Pending));

        Assert.Empty(await BusyAsync(other, unkeyed));
    }

    [Fact]
    public async Task SecondUnfinishedItemForTheSameKeyAndRecord_IsRefused()
    {
        var target = Guid.CreateVersion7();
        await SeedAsync((target, Key, TaskRunItemStatus.Pending));

        using IServiceScope scope = host.Services.CreateScope();
        ITaskStore store = Store(scope);
        (TaskRun run, TaskRunItem[] items) = RunOf((target, Key, TaskRunItemStatus.Pending));
        store.AddRun(run, items);

        Assert.Equal(StartedRunSave.RecordBusy, await store.TrySaveStartedRunAsync(CancellationToken.None));
        Assert.Equal(1, await Context(scope).TaskRunItems.CountAsync());
        Assert.Equal(1, await Context(scope).TaskRuns.CountAsync());
    }

    [Theory]
    [InlineData(TaskRunItemStatus.Succeeded)]
    [InlineData(TaskRunItemStatus.Skipped)]
    public async Task FinishedItem_LetsTheRecordBeTakenAgain(TaskRunItemStatus finished)
    {
        var target = Guid.CreateVersion7();
        await SeedAsync((target, Key, finished));

        await SeedAsync((target, Key, TaskRunItemStatus.Pending));

        Assert.Equal([target], await BusyAsync(target));
    }

    [Fact]
    public async Task CompleteRun_CountsSkippedItems_AsFinished()
    {
        Guid runId = await SeedAsync(
            (Guid.CreateVersion7(), Key, TaskRunItemStatus.Succeeded),
            (Guid.CreateVersion7(), Key, TaskRunItemStatus.Skipped));

        using IServiceScope scope = host.Services.CreateScope();
        await Store(scope).CompleteRunIfFinishedAsync(runId, now, CancellationToken.None);

        TaskRun run = await Context(scope).TaskRuns.AsNoTracking().SingleAsync(one => one.Id == runId);
        Assert.Equal(TaskRunStatus.Completed, run.Status);
        Assert.Equal(1, run.Succeeded);
        Assert.Equal(1, run.SkippedCount);
    }

    [Fact]
    public async Task RelinkedStaleItem_StaysBusy()
    {
        var target = Guid.CreateVersion7();
        Guid runId = await SeedAsync((target, Key, TaskRunItemStatus.Running));

        using IServiceScope scope = host.Services.CreateScope();
        Guid itemId = await Context(scope).TaskRunItems.Where(item => item.RunId == runId).Select(item => item.Id).SingleAsync();
        Assert.True(await Store(scope).RelinkStaleRunItemAsync(
            itemId, Guid.CreateVersion7(), now.AddHours(1), now.AddMinutes(30), CancellationToken.None));

        TaskRunItemStatus status = await Context(scope).TaskRunItems.AsNoTracking()
            .Where(item => item.Id == itemId).Select(item => item.Status).SingleAsync();
        Assert.Equal(TaskRunItemStatus.Retrying, status);
        Assert.Equal([target], await BusyAsync(target));
    }

    private static ITaskStore Store(IServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<ITaskStoreResolver>().For(TasksDbContext.Schema);

    private static TasksDbContext Context(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<TasksDbContext>();

    private static (TaskRun Run, TaskRunItem[] Items) RunOf(params (Guid Target, string? Key, TaskRunItemStatus Status)[] seeds)
    {
        var definition = new TaskRunDefinition(
            null, TaskRunTrigger.Manual, new UserId(Guid.CreateVersion7()), Guid.CreateVersion7(), "root", Key, "{}");
        var run = TaskRun.Start(definition, seeds.Length, now);
        TaskRunItem[] items = [.. seeds.Select(seed => ItemOf(run.Id, seed.Target, seed.Key, seed.Status))];

        return (run, items);
    }

    private static TaskRunItem ItemOf(Guid runId, Guid target, string? key, TaskRunItemStatus status)
    {
        var item = TaskRunItem.Create(runId, target, now, exclusiveKey: key);

        switch (status)
        {
            case TaskRunItemStatus.Running:
                item.MarkRunning(now);
                break;
            case TaskRunItemStatus.Retrying:
                item.MarkRetrying("code", "description", now);
                break;
            case TaskRunItemStatus.Succeeded:
                item.MarkSucceeded(now);
                break;
            case TaskRunItemStatus.Failed:
                item.MarkFailed("code", "description", now);
                break;
            case TaskRunItemStatus.Cancelled:
                item.MarkCancelled(now);
                break;
            case TaskRunItemStatus.Skipped:
                item.MarkSkipped("code", "description", now);
                break;
        }

        return item;
    }

    private async Task<Guid> SeedAsync(params (Guid Target, string? Key, TaskRunItemStatus Status)[] seeds)
    {
        using IServiceScope scope = host.Services.CreateScope();
        ITaskStore store = Store(scope);
        (TaskRun run, TaskRunItem[] items) = RunOf(seeds);
        store.AddRun(run, items);
        await store.SaveAsync(CancellationToken.None);

        return run.Id;
    }

    private async Task<IReadOnlyCollection<Guid>> BusyAsync(params Guid[] targets)
    {
        using IServiceScope scope = host.Services.CreateScope();

        return await Store(scope).ListBusyTargetsAsync(Key, targets, CancellationToken.None);
    }
}
