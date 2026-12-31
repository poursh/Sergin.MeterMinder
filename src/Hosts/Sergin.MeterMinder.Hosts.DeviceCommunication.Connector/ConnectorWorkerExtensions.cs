using Sergin.MeterMinder.DeviceCommunication;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.SharedKernel.Application.Events.Integration;
using Sergin.SharedKernel.Infrastructure.Events.Integration;
using Sergin.SharedKernel.Hosts.Outbox;
using Sergin.SharedKernel.Hosts.Tasks;

namespace Sergin.MeterMinder.Hosts.DeviceCommunication.Connector;

public static class ConnectorWorkerExtensions
{
    // What AddSerginCore adds that the worker must not run. The three task services: the worker composes DeviceCommunicationModule, whose
    // context holds the dc task tables, but it runs no task (Hosts.All runs them: they call DeviceManagement in process, and it has
    // the engine). The outbox relay: the worker has no consumer (DeviceManagement's firmware report is Hosts.All's), and a relay
    // with no handler marks its rows processed. The worker still writes outbox rows in the saves that raise events; Hosts.All
    // relays the dc outbox from the same database. The standards check: AddConnectorListener adds it after its schema check, which
    // may wait for the migrations.
    private static readonly Type[] unwantedServices =
        [typeof(TaskTriggerRebuildService), typeof(TaskPurgeService), typeof(TaskRunItemRecoveryService), typeof(OutboxRelayService),
            typeof(DeviceStandardsCheck)];

    /// <summary>
    /// The Device Communication module run as the <c>connector</c> system identity: its device profiles, outbox and Data Protection key
    /// ring. Without the task services: with no task engine here the trigger rebuild would refuse start, and the recovery would
    /// hand dc run items to this host. Without the outbox relay: the worker writes outbox rows and never relays them.
    /// </summary>
    public static HostApplicationBuilder AddConnectorWorker(this HostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddSerginWorker([new DeviceCommunicationModule()], "connector");

        // The one event the Connector publishes that is declared in another module's Contracts, because that module consumes it
        // and may not reference a Connector type. Hosts.All composes DeviceManagement, so its registry already names it there;
        // the worker composes the Connector alone and needs it named to write the outbox row. Only here: a second source with
        // the same name would make Hosts.All's registry refuse to build.
        builder.Services.AddSingleton<IIntegrationEventSource>(new TypesIntegrationEventSource(typeof(DeviceFirmwareReportedIntegrationEvent)));

        ServiceDescriptor[] runners =
        [
            .. builder.Services.Where(service => service.ServiceType == typeof(IHostedService) && unwantedServices.Contains(service.ImplementationType)),
        ];
        foreach (ServiceDescriptor runner in runners)
        {
            builder.Services.Remove(runner);
        }

        return builder;
    }
}
