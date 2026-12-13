using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Sergin.MeterMinder.Hosts.Connector;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Hosts.Tasks;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Hosting;

public sealed class WorkerHostTests
{
    [Fact]
    public void AddSerginWorker_ResolvesASystemIdentity()
    {
        HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sergin:ConnectionStrings:Database"] = "Host=localhost",
            ["Sergin:ApplicationName"] = "test",
        });

        builder.AddSerginWorker([], "connector");

        using IHost host = builder.Build();
        using IServiceScope scope = host.Services.CreateScope();
        IUserContext user = scope.ServiceProvider.GetRequiredService<IUserContext>();

        Assert.IsAssignableFrom<ISystemUserContext>(user);
        Assert.Equal("connector", user.UserName);
    }

    // The module holds the cn task tables, so AddSerginCore adds the task services; with no engine in the worker the trigger
    // rebuild refused start ("no ITaskEngine is registered"). The worker runs no task: Hosts.All does.
    [Fact]
    public void The_connector_worker_runs_no_task_services()
    {
        HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sergin:ConnectionStrings:Database"] = "Host=localhost",
            ["Sergin:ApplicationName"] = "test",
        });

        builder.AddConnectorWorker();

        Type[] taskServices = [typeof(TaskTriggerRebuildService), typeof(TaskPurgeService), typeof(TaskRunItemRecoveryService)];
        Assert.DoesNotContain(
            builder.Services,
            service => service.ServiceType == typeof(IHostedService) && taskServices.Contains(service.ImplementationType));
    }
}
