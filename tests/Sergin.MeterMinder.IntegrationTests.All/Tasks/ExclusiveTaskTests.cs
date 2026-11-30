using System.Collections.Concurrent;
using System.Reflection;
using ErrorOr;
using MediatR;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Commands.Configuration;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Application.Tasks.Commands;
using Sergin.SharedKernel.Domain.Tasks;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.Tasks;

/// <summary>
/// A task declaring <c>OnePerRecord()</c>: a record with an unfinished item of it is refused, or skipped in a run over
/// several records, on every start path. The fake engine runs nothing until drained, so a started record stays busy.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class ExclusiveTaskTests(SerginWebApiFactory<Program> factory) : IAsyncLifetime
{
    private const string Name = "tst.probes.exclusive";
    private const string Code = "Tasks.AlreadyRunningOnRecord";
    private const string Schema = TasksDbContext.Schema;

    private readonly ConcurrentQueue<string> warnings = new();
    private readonly BlindBusyCheck blind = new();

    private WebApplicationFactory<Program> host = default!;
    private RbacScenario tree = default!;
    private TestCaller caller = default!;

    private FakeTaskEngine Engine => host.Services.GetRequiredService<FakeTaskEngine>();

    public async Task InitializeAsync()
    {
        host = TaskTestHost.Create(factory, builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<FakeTaskEngine>();
            services.Replace(ServiceDescriptor.Singleton<ITaskEngine>(provider => provider.GetRequiredService<FakeTaskEngine>()));
            services.AddTransient<IRequestHandler<ExclusiveProbeCommand, ErrorOr<Success>>, ExclusiveProbeCommandHandler>();
            services.AddSingleton<ProbeGate>();
            services.AddTransient<IRequestHandler<SlowProbeCommand, ErrorOr<Success>>, SlowProbeCommandHandler>();
            services.AddSingleton<ILoggerProvider>(new WarningCollector(warnings));
            services.AddSingleton(ModuleConfigurationSource.FromTypesInSchema(Schema, typeof(ExclusiveProbeCommandConfiguration)));
            blind.Decorate(services);
        }));

        await TaskTestHost.ResetSchemaAsync(host);
        tree = await RbacScenario.BuildAsync(host);
        caller = await tree.CreateGrantedCallerAsync(
            tree.North, ScheduleProbePermissions.Touch.Permission, TaskPermissions.Manage.Permission);
    }

    public async Task DisposeAsync()
    {
        host.Services.GetRequiredService<ProbeGate>().Release();
        await host.DisposeAsync();
    }

    [Fact]
    public async Task SecondStart_OnABusyRecord_IsRefused_AndWritesNothing()
    {
        ScheduleProbe probe = await CreateProbeAsync();
        Assert.False((await StartAsync(caller, tree.North, Target(probe, "Meter 1"))).IsError);

        ErrorOr<TaskRunStartedResponse> second = await StartAsync(caller, tree.North, Target(probe, "Meter 1"));

        Error error = Assert.Single(second.Errors);
        Assert.Equal(Code, error.Code);
        Assert.Equal(ErrorType.Conflict, error.Type);
        Assert.Equal($"{Name} is already running on Meter 1.", error.Description);
        Assert.Single(await RunsAsync());
        Assert.Single(Engine.QueuedItems);
    }

    [Fact]
    public async Task Start_OnAnotherRecord_Runs()
    {
        ScheduleProbe busy = await CreateProbeAsync();
        ScheduleProbe free = await CreateProbeAsync();
        await StartAsync(caller, tree.North, Target(busy));

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(caller, tree.North, Target(free));

        Assert.False(started.IsError, started.IsError ? started.FirstError.Code : string.Empty);
        Assert.Equal(0, started.Value.Skipped);
    }

    [Fact]
    public async Task Start_ByAnotherUserInAnotherScope_IsRefused()
    {
        ScheduleProbe probe = await CreateProbeAsync();
        await StartAsync(caller, tree.North, Target(probe));
        TestCaller other = await tree.CreateGrantedCallerAsync(tree.Company, ScheduleProbePermissions.Touch.Permission);

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(other, tree.Company, Target(probe));

        Assert.Equal(Code, started.FirstError.Code);
    }

    [Fact]
    public async Task AnotherTask_OnTheSameRecord_Runs()
    {
        ScheduleProbe probe = await CreateProbeAsync();
        await StartAsync(caller, tree.North, Target(probe));

        ErrorOr<TaskRunStartedResponse> other = await SendAsync(
            caller, tree.North, new StartTaskCommand(new SlowProbeCommand(new(Guid.Empty), "x"), [Target(probe)]));

        Assert.False(other.IsError, other.IsError ? other.FirstError.Code : string.Empty);
    }

    [Fact]
    public async Task ATaskWithoutTheSetting_Overlaps()
    {
        ScheduleProbe probe = await CreateProbeAsync();
        var command = new StartTaskCommand(new SlowProbeCommand(new(Guid.Empty), "x"), [Target(probe)]);

        Assert.False((await SendAsync(caller, tree.North, command)).IsError);
        Assert.False((await SendAsync(caller, tree.North, command)).IsError);

        Assert.Equal(2, Engine.QueuedItems.Count);
    }

    [Theory]
    [InlineData("x")]
    [InlineData(ExclusiveProbeCommandHandler.Fail)]
    public async Task Start_AfterTheItemEnds_Runs(string note)
    {
        ScheduleProbe probe = await CreateProbeAsync();
        await SendAsync(caller, tree.North, new StartTaskCommand(Exclusive(note), [Target(probe)]));
        await Engine.DrainAsync(host.Services);

        Assert.False((await StartAsync(caller, tree.North, Target(probe))).IsError);
    }

    [Fact]
    public async Task Start_AfterTheRunIsCancelled_Runs()
    {
        ScheduleProbe probe = await CreateProbeAsync();
        ErrorOr<TaskRunStartedResponse> first = await StartAsync(caller, tree.North, Target(probe));
        TaskRunRef run = first.Value.Run;
        Assert.False((await SendAsync(caller, tree.North, new CancelTaskRunCommand(run.Schema, run.RunId))).IsError);

        Assert.False((await StartAsync(caller, tree.North, Target(probe))).IsError);
    }

    [Fact]
    public async Task BulkStart_SkipsBusyRecords()
    {
        ScheduleProbe busy = await CreateProbeAsync();
        ScheduleProbe first = await CreateProbeAsync();
        ScheduleProbe second = await CreateProbeAsync();
        await StartAsync(caller, tree.North, Target(busy));

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(caller, tree.North, Target(busy), Target(first), Target(second));

        Assert.False(started.IsError, started.IsError ? started.FirstError.Code : string.Empty);
        Assert.Equal(1, started.Value.Skipped);
        IReadOnlyCollection<TaskRunItem> items = await ItemsAsync(started.Value.Run.RunId);
        Assert.Equal(3, items.Count);
        TaskRunItem skipped = Assert.Single(items, item => item.Status == TaskRunItemStatus.Skipped);
        Assert.Equal(busy.Id.Value, skipped.TargetId);
        Assert.Equal(Code, skipped.ErrorCode);
        Assert.Equal("Skipped: already running on this record.", skipped.ErrorDescription);
        Assert.Null(skipped.EngineJobId);
        Assert.Equal(3, Engine.QueuedItems.Count);

        await Engine.DrainAsync(host.Services);

        TaskRun run = Assert.Single(await RunsAsync(), one => one.Id == started.Value.Run.RunId);
        Assert.Equal(TaskRunStatus.Completed, run.Status);
        Assert.Equal(2, run.Succeeded);
        Assert.Equal(1, run.SkippedCount);
    }

    [Fact]
    public async Task BulkStart_AllBusy_IsRefused()
    {
        ScheduleProbe first = await CreateProbeAsync();
        ScheduleProbe second = await CreateProbeAsync();
        await StartAsync(caller, tree.North, Target(first), Target(second));

        ErrorOr<TaskRunStartedResponse> again = await StartAsync(caller, tree.North, Target(first), Target(second));

        Error error = Assert.Single(again.Errors);
        Assert.Equal(Code, error.Code);
        Assert.Equal($"{Name} is already running on all 2 selected records.", error.Description);
        Assert.Single(await RunsAsync());
    }

    [Fact]
    public async Task RunOnce_AllBusy_IsRefused()
    {
        ScheduleProbe probe = await CreateProbeAsync();
        await StartAsync(caller, tree.North, Target(probe));

        ErrorOr<TaskScheduleRunStartedResponse> once = await SendAsync(
            caller, tree.North, new RunTaskOnceCommand(Schema, Exclusive("x"), [new(probe.Id.Value)]));

        Assert.Equal(Code, once.FirstError.Code);
        Assert.Single(await RunsAsync());
    }

    [Fact]
    public async Task RunNow_AllBusy_SavesOneSkippedRun_AndAnswersTheRefusal()
    {
        ScheduleProbe probe = await CreateProbeAsync();
        TaskSchedule schedule = await CreateScheduleAsync(probe);
        await StartAsync(caller, tree.North, Target(probe));

        ErrorOr<TaskScheduleRunStartedResponse> now = await SendAsync(
            caller, tree.North, new RunTaskScheduleNowCommand(Schema, schedule.Id));

        Assert.Equal(Code, now.FirstError.Code);
        await AssertOneSkippedRunAsync(schedule);
    }

    [Fact]
    public async Task CronFire_AllBusy_SavesOneSkippedRun_WithNoWarning()
    {
        ScheduleProbe probe = await CreateProbeAsync();
        TaskSchedule schedule = await CreateScheduleAsync(probe);
        await StartAsync(caller, tree.North, Target(probe));

        using (IServiceScope scope = host.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ITaskScheduleRunner>()
                .FireAsync(Schema, schedule.Id, CancellationToken.None);
        }

        await AssertOneSkippedRunAsync(schedule);
        Assert.DoesNotContain(warnings, category => category.EndsWith("TaskScheduleRunner", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LostRace_SavesTheBusyRecordAsSkipped()
    {
        ScheduleProbe busy = await CreateProbeAsync();
        ScheduleProbe free = await CreateProbeAsync();
        await StartAsync(caller, tree.North, Target(busy));
        blind.Arm();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(caller, tree.North, Target(busy), Target(free));

        Assert.False(started.IsError, started.IsError ? started.FirstError.Code : string.Empty);
        Assert.Equal(1, started.Value.Skipped);
        Assert.Equal(2, (await RunsAsync()).Count);
        Assert.Equal(2, Engine.QueuedItems.Count);
    }

    [Fact]
    public async Task ConcurrentStarts_LeaveOneUnfinishedItem()
    {
        ScheduleProbe probe = await CreateProbeAsync();

        ErrorOr<TaskRunStartedResponse>[] answers = await Task.WhenAll(
            Enumerable.Range(0, 8).Select(_ => Task.Run(() => StartAsync(caller, tree.North, Target(probe)))));

        Assert.Single(answers, answer => !answer.IsError);
        Assert.All(answers.Where(answer => answer.IsError), answer => Assert.Equal(Code, answer.FirstError.Code));

        using IServiceScope scope = host.Services.CreateScope();
        TasksDbContext context = scope.ServiceProvider.GetRequiredService<TasksDbContext>();
        Assert.Equal(1, await context.TaskRunItems.CountAsync(item => item.Status == TaskRunItemStatus.Pending));
    }

    [Fact]
    public async Task EngineFailure_LeavesSkippedItems()
    {
        ScheduleProbe busy = await CreateProbeAsync();
        ScheduleProbe free = await CreateProbeAsync();
        await StartAsync(caller, tree.North, Target(busy));
        Engine.FailNextCall = true;

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(caller, tree.North, Target(busy), Target(free));

        Assert.Equal(TaskErrors.EngineUnavailable.Code, started.FirstError.Code);
        TaskRun run = Assert.Single(await RunsAsync(), one => one.Total == 2);
        Assert.Equal(TaskRunStatus.Completed, run.Status);
        Assert.Equal(1, run.Failed);
        Assert.Equal(1, run.SkippedCount);
    }

    private static ExclusiveProbeCommand Exclusive(string note) => new(new(Guid.Empty), note);

    private static TaskTarget Target(ScheduleProbe probe, string? label = null) => new(probe.Id.Value, label);

    private Task<ErrorOr<TaskRunStartedResponse>> StartAsync(IUserContext user, Guid scopeId, params TaskTarget[] targets) =>
        SendAsync(user, scopeId, new StartTaskCommand(Exclusive("x"), targets));

    private async Task<ErrorOr<T>> SendAsync<T>(IUserContext user, Guid scopeId, IRequest<ErrorOr<T>> request)
    {
        using IServiceScope circuit = host.Services.CreateScope();
        circuit.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = user;
        circuit.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scopeId);

        return await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendAsync(request);
    }

    private async Task<ScheduleProbe> CreateProbeAsync()
    {
        using IServiceScope scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(tree.Feeder1);
        TasksDbContext context = scope.ServiceProvider.GetRequiredService<TasksDbContext>();

        var probe = ScheduleProbe.Create();
        context.Probes.Add(probe);
        await context.SaveChangesAsync();

        return probe;
    }

    private async Task<TaskSchedule> CreateScheduleAsync(ScheduleProbe probe)
    {
        using IServiceScope scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(tree.North);
        var schedule = TaskSchedule.Create(
            Name, TaskCommandFactory.ToArguments(Exclusive("scheduled")), [new TaskScheduleTarget(probe.Id.Value)], "0 * * * *", "UTC", caller.Id);

        ITaskStore store = scope.ServiceProvider.GetRequiredService<ITaskStoreResolver>().For(Schema);
        store.AddTask(schedule);
        await store.SaveAsync(CancellationToken.None);

        return schedule;
    }

    private async Task AssertOneSkippedRunAsync(TaskSchedule schedule)
    {
        TaskRun run = Assert.Single(await RunsAsync(), one => one.ScheduleId == schedule.Id);
        Assert.Equal(TaskRunStatus.Completed, run.Status);
        Assert.Equal(1, run.SkippedCount);
        Assert.All(await ItemsAsync(run.Id), item => Assert.Equal(TaskRunItemStatus.Skipped, item.Status));
        Assert.Single(Engine.QueuedItems);
    }

    private async Task<IReadOnlyCollection<TaskRun>> RunsAsync()
    {
        using IServiceScope scope = host.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<TasksDbContext>().TaskRuns.AsNoTracking().ToListAsync();
    }

    private async Task<IReadOnlyCollection<TaskRunItem>> ItemsAsync(Guid runId)
    {
        using IServiceScope scope = host.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<TasksDbContext>()
            .TaskRunItems.AsNoTracking().Where(item => item.RunId == runId).ToListAsync();
    }

    /// <summary>Wraps the tst store so that, once armed, its next busy check answers "nothing busy", as a lost race does.</summary>
    private sealed class BlindBusyCheck
    {
        private int armed;

        public void Arm() => Interlocked.Exchange(ref armed, 1);

        public bool TakeShot() => Interlocked.Exchange(ref armed, 0) == 1;

        public void Decorate(IServiceCollection services)
        {
            ServiceDescriptor inner = services.Last(descriptor =>
                descriptor.ServiceType == typeof(ITaskStore) && Equals(descriptor.ServiceKey, Schema));
            services.Remove(inner);
            services.AddKeyedScoped<ITaskStore>(Schema, (provider, key) =>
            {
                ITaskStore proxy = DispatchProxy.Create<ITaskStore, BlindBusyCheckStore>();
                var blindStore = (BlindBusyCheckStore)(object)proxy;
                blindStore.Inner = (ITaskStore)inner.KeyedImplementationFactory!(provider, key);
                blindStore.Armed = TakeShot;
                return proxy;
            });
        }
    }

    private sealed class WarningCollector(ConcurrentQueue<string> categories) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new Collecting(categoryName, categories);

        public void Dispose()
        {
        }

        private sealed class Collecting(string category, ConcurrentQueue<string> categories) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (logLevel >= LogLevel.Warning)
                {
                    categories.Enqueue(category);
                }
            }
        }
    }
}

/// <summary>The proxy behind <see cref="ExclusiveTaskTests"/>' lost race; not sealed, since the runtime derives from it.</summary>
public class BlindBusyCheckStore : DispatchProxy
{
    internal ITaskStore Inner { get; set; } = default!;

    internal Func<bool> Armed { get; set; } = default!;

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);

        return targetMethod.Name == nameof(ITaskStore.ListBusyTargetsAsync) && Armed()
            ? Task.FromResult<IReadOnlyCollection<Guid>>([])
            : targetMethod.Invoke(Inner, args);
    }
}
