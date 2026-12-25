using ErrorOr;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Commands.Types;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Application.Tasks.Commands;
using Sergin.SharedKernel.Domain.Tasks;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.Tasks;

/// <summary>
/// How many run items the in-process engine executes at once: <c>Sergin:Tasks:MaxConcurrentItems</c>, not the core count,
/// so tasks that only wait do not stop the others.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class InProcessConcurrencyTests(SerginWebApiFactory<Program> factory) : IAsyncLifetime
{
    private const string LimitKey = "Sergin:Tasks:MaxConcurrentItems";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private WebApplicationFactory<Program>? host;
    private RbacScenario tree = default!;
    private TestCaller caller = default!;

    private WebApplicationFactory<Program> Host => host ?? throw new InvalidOperationException("StartHostAsync was not called.");

    private ProbeGate Gate => Host.Services.GetRequiredService<ProbeGate>();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (host is not null)
        {
            Gate.Release();
            await host.DisposeAsync();
        }
    }

    [Fact]
    public async Task Limit_HoldsTheNextItem_UntilAPlaceIsFree()
    {
        await StartHostAsync("2");

        Guid run = await StartAsync(new SlowProbeCommand(new(Guid.Empty), "slow"), 3);
        await UntilAsync(() => Task.FromResult(Gate.Entered == 2), "two items hold the two places");

        await Task.Delay(TimeSpan.FromSeconds(1));
        Assert.Equal(2, Gate.Entered);
        Assert.Equal(1, await CountAsync(run, TaskRunItemStatus.Pending));

        Gate.Release();
        await UntilCompletedAsync(run, succeeded: 3);
    }

    [Fact]
    public async Task DefaultLimit_WaitingItems_DoNotStopAnotherTask()
    {
        const int waiting = 63;
        await StartHostAsync(limit: null);

        Guid slow = await StartAsync(new SlowProbeCommand(new(Guid.Empty), "slow"), waiting);
        await UntilAsync(() => Task.FromResult(Gate.Entered == waiting), "every waiting item holds a place");

        Guid other = await StartAsync(new TouchProbeCommand(new(Guid.Empty), new ProbeNote("not stopped")), 1);
        await UntilCompletedAsync(other, succeeded: 1);
        Assert.Equal(waiting, await CountAsync(slow, TaskRunItemStatus.Running));

        Gate.Release();
        await UntilCompletedAsync(slow, waiting);
    }

    [Fact]
    public void ZeroLimit_RefusesStart()
    {
        using WebApplicationFactory<Program> refused = CreateHost("0");

        OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => refused.CreateClient());

        Assert.Contains(LimitKey, failure.Message, StringComparison.Ordinal);
    }

    private WebApplicationFactory<Program> CreateHost(string? limit) => TaskTestHost.Create(
        factory,
        builder =>
        {
            if (limit is not null)
            {
                builder.UseSetting(LimitKey, limit);
            }

            builder.ConfigureServices(services =>
            {
                services.AddSingleton<ProbeGate>();
                services.AddSingleton<ProbeFailureSwitch>();
                services.AddTransient<IRequestHandler<SlowProbeCommand, ErrorOr<Success>>, SlowProbeCommandHandler>();
                services.AddScoped<IValidator<SlowProbeCommand>, SlowProbeCommandValidator>();
                services.AddTransient<IRequestHandler<TouchProbeCommand, ErrorOr<Success>>, TouchProbeCommandHandler>();
                services.AddScoped<IValidator<TouchProbeCommand>, TouchProbeCommandValidator>();
            });
        },
        standInEngine: true);

    private async Task StartHostAsync(string? limit)
    {
        host = CreateHost(limit);
        await TaskTestHost.ResetSchemaAsync(host);
        tree = await RbacScenario.BuildAsync(host);
        caller = await tree.CreateGrantedCallerAsync(tree.North, ScheduleProbePermissions.Touch.Permission);
    }

    /// <summary>Starts one run of <paramref name="template"/> over that many new probes: one item each.</summary>
    private async Task<Guid> StartAsync<TCommand>(TCommand template, int probes)
        where TCommand : ITaskCommand<ScheduleProbe, ScheduleProbeId>, ISelectable
    {
        List<TaskTarget> targets = [];

        using (IServiceScope scope = Host.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(tree.Feeder1);
            TasksDbContext context = scope.ServiceProvider.GetRequiredService<TasksDbContext>();

            for (int i = 0; i < probes; i++)
            {
                var probe = ScheduleProbe.Create();
                context.Probes.Add(probe);
                targets.Add(new TaskTarget(probe.Id.Value));
            }

            await context.SaveChangesAsync();
        }

        using IServiceScope circuit = Host.Services.CreateScope();
        circuit.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        circuit.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(tree.North);

        ErrorOr<TaskRunStartedResponse> started = await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .StartTaskAsync(template, targets);
        Assert.False(started.IsError, started.IsError ? started.FirstError.Code : string.Empty);

        return started.Value.Run.RunId;
    }

    private async Task<int> CountAsync(Guid run, TaskRunItemStatus status)
    {
        using IServiceScope scope = Host.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<TasksDbContext>()
            .TaskRunItems.CountAsync(item => item.RunId == run && item.Status == status);
    }

    private async Task UntilCompletedAsync(Guid run, int succeeded)
    {
        await UntilAsync(
            async () =>
            {
                using IServiceScope scope = Host.Services.CreateScope();

                return await scope.ServiceProvider.GetRequiredService<TasksDbContext>()
                    .TaskRuns.AnyAsync(one => one.Id == run && one.Status == TaskRunStatus.Completed);
            },
            "the run completes");

        Assert.Equal(succeeded, await CountAsync(run, TaskRunItemStatus.Succeeded));
    }

    private static async Task UntilAsync(Func<Task<bool>> condition, string what)
    {
        DateTime deadline = DateTime.UtcNow + Patience;

        while (!await condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Not within {Patience}: {what}.");
            }

            await Task.Delay(50);
        }
    }
}
