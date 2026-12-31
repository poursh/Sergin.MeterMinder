using OpenTelemetry.Metrics;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.MeterMinder.Hosts.DeviceCommunication.Connector;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
builder.AddServiceDefaults("connector");
builder.Services.ConfigureOpenTelemetryMeterProvider(metrics => metrics.AddMeter(OnlineDevices.MeterName));

// The Device Communication module, run as the "connector" system identity, with no task services: Hosts.All runs the tasks.
// The worker does not migrate; Hosts.All applies the dc migrations.
builder.AddConnectorWorker();
builder.AddConnectorListener(listeners => listeners.AddGoldcard());

return await builder.Build().RunForExitCodeAsync();
