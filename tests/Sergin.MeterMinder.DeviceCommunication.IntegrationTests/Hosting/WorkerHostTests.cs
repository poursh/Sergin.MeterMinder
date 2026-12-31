using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Sergin.MeterMinder.Hosts.DeviceCommunication.Connector;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Events;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.SharedKernel.Application.Events.Integration;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Hosts.Outbox;
using Sergin.SharedKernel.Hosts.Tasks;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Hosting;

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

    // The module holds the dc task tables, so AddSerginCore adds the task services; with no engine in the worker the trigger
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

    // The listener's own hosted services, in the order they start (they stop the other way round). The presence writer comes with
    // the listener alone: a host that only composes the module (Hosts.All) has no socket to report.
    [Fact]
    public void Listener_runs_the_request_worker_and_the_presence_writer_and_the_module_neither()
    {
        HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sergin:ConnectionStrings:Database"] = "Host=localhost",
            ["Sergin:ApplicationName"] = "test",
        });
        builder.AddConnectorWorker();
        Assert.DoesNotContain(HostedOf(builder), type => type.Namespace == typeof(DevicePresenceWriter).Namespace);

        builder.AddConnectorListener();

        Assert.Equal(
            [typeof(ConnectorSchemaCheck), typeof(CosemRequestWorker), typeof(DevicePresenceWriter)],
            HostedOf(builder).Where(type => type.Namespace == typeof(DevicePresenceWriter).Namespace));
    }

    // The module's own check would run before the schema check, which may wait for the migrations.
    [Fact]
    public void Standards_check_runs_once_after_the_schema_check()
    {
        HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sergin:ConnectionStrings:Database"] = "Host=localhost",
            ["Sergin:ApplicationName"] = "test",
        });
        builder.AddConnectorWorker();
        Assert.DoesNotContain(typeof(DeviceStandardsCheck), HostedOf(builder));

        builder.AddConnectorListener();

        List<Type> hosted = [.. HostedOf(builder)];
        Assert.Single(hosted, typeof(DeviceStandardsCheck));
        Assert.Equal(hosted.IndexOf(typeof(ConnectorSchemaCheck)) + 1, hosted.IndexOf(typeof(DeviceStandardsCheck)));
    }

    private static IEnumerable<Type> HostedOf(HostApplicationBuilder builder) =>
        builder.Services.Where(service => service.ServiceType == typeof(IHostedService)).Select(service => service.ImplementationType).OfType<Type>();

    // The worker writes the firmware event's outbox row in the save that records the text, so its registry must name it: the event
    // is declared in DeviceManagement's Contracts, a module the worker does not compose. Without this the read-firmware step
    // failed on every meter with "not a registered integration event type" (found by running the worker against a database).
    [Fact]
    public void The_worker_names_every_event_it_publishes()
    {
        HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sergin:ConnectionStrings:Database"] = "Host=localhost",
            ["Sergin:ApplicationName"] = "test",
        });

        builder.AddConnectorWorker();

        using IHost host = builder.Build();
        IIntegrationEventTypeRegistry registry = host.Services.GetRequiredService<IIntegrationEventTypeRegistry>();
        Assert.Equal("dc.device.firmware-reported.v1", registry.NameOf(typeof(DeviceFirmwareReportedIntegrationEvent)));
        Assert.Equal("dc.device.read.v1", registry.NameOf(typeof(DeviceReadIntegrationEvent)));
    }

    // Rows written before the energy became optional wait in the outbox too, so both shapes must be readable.
    [Theory]
    [InlineData("123456", 123456L)]
    [InlineData("null", null)]
    public void Stored_read_event_is_readable_with_and_without_energy(string stored, long? expected)
    {
        HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sergin:ConnectionStrings:Database"] = "Host=localhost",
            ["Sergin:ApplicationName"] = "test",
        });
        builder.AddConnectorWorker();
        using IHost host = builder.Build();
        IIntegrationEventSerializer serializer = host.Services.GetRequiredService<IIntegrationEventSerializer>();
        string content = $$"""
            {"id":"019b0000-0000-7000-8000-000000000001","occurredOnUtc":"2026-12-06T10:30:00Z","deviceId":"019b0000-0000-7000-8000-000000000002",
             "logicalDeviceName":"SRG0010710000001","meterClock":"2026-12-06T10:29:58+00:00","serialNumber":"10000001","activeEnergyImportWh":{{stored}}}
            """;

        DeviceReadIntegrationEvent read = Assert.IsType<DeviceReadIntegrationEvent>(serializer.Deserialize("dc.device.read.v1", content));

        Assert.Equal(expected, read.ActiveEnergyImportWh);
        Assert.Contains($"\"activeEnergyImportWh\":{stored}", serializer.Serialize(read), StringComparison.Ordinal);
    }

    // Both hosts share the database and Hosts.All relays the dc outbox to its consumers (DeviceManagement's firmware report
    // among them). The worker has no such consumer, so a relay here would mark those rows processed with no handler.
    [Fact]
    public void Worker_has_no_outbox_relay()
    {
        HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sergin:ConnectionStrings:Database"] = "Host=localhost",
            ["Sergin:ApplicationName"] = "test",
        });

        builder.AddConnectorWorker();

        Assert.DoesNotContain(
            builder.Services,
            service => service.ServiceType == typeof(IHostedService) && service.ImplementationType == typeof(OutboxRelayService));

        using IHost host = builder.Build();
        Assert.DoesNotContain(host.Services.GetServices<IHostedService>(), hosted => hosted is OutboxRelayService);
    }
}
