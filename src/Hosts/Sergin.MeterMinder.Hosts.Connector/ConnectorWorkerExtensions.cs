using Sergin.MeterMinder.Connector;
using Sergin.SharedKernel.Hosts.Tasks;

namespace Sergin.MeterMinder.Hosts.Connector;

public static class ConnectorWorkerExtensions
{
    // What AddSerginCore adds for a module that holds task tables. The worker composes ConnectorModule, whose context holds the
    // cn task tables, but it runs no task: Hosts.All runs them (they call DeviceManagement in process) and has the engine.
    private static readonly Type[] taskServices =
        [typeof(TaskTriggerRebuildService), typeof(TaskPurgeService), typeof(TaskRunItemRecoveryService)];

    /// <summary>
    /// The Connector module run as the <c>connector</c> system identity: its device profiles, outbox and Data Protection key
    /// ring. Without the task services: with no task engine here the trigger rebuild would refuse start, and the recovery would
    /// hand cn run items to this host.
    /// </summary>
    public static HostApplicationBuilder AddConnectorWorker(this HostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddSerginWorker([new ConnectorModule()], "connector");

        ServiceDescriptor[] runners =
        [
            .. builder.Services.Where(service => service.ServiceType == typeof(IHostedService) && taskServices.Contains(service.ImplementationType)),
        ];
        foreach (ServiceDescriptor runner in runners)
        {
            builder.Services.Remove(runner);
        }

        return builder;
    }
}
