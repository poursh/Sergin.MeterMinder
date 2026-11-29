using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sergin.SharedKernel.Domain.Tasks;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Tasks;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Tasks;

/// <summary>A context with the task tables and no outbox cannot raise the finished alert, so host start refuses it by name.</summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class TaskOutboxGuardTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public void Host_RefusesTasksContextWithoutOutbox()
    {
        using WebApplicationFactory<Program> host = TaskTestHost.Create(
            factory,
            builder => builder.ConfigureServices(services =>
                services.AddSingleton(new TasksRegistration("zz", typeof(NoOutboxTasksContext)))),
            hostedServices: true);

        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => host.CreateClient());

        Assert.Contains(typeof(NoOutboxTasksContext).FullName!, failure.Message, StringComparison.Ordinal);
    }

    /// <summary>Opts into tasks and nothing else; only its type is read, it is never built.</summary>
    private abstract class NoOutboxTasksContext : DbContext, ITasksDbContext
    {
        public DbSet<TaskSchedule> TaskSchedules => Set<TaskSchedule>();

        public DbSet<TaskRun> TaskRuns => Set<TaskRun>();

        public DbSet<TaskRunItem> TaskRunItems => Set<TaskRunItem>();
    }
}
