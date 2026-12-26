using OpenTelemetry.Metrics;
using Sergin.MeterMinder.Connector.Infrastructure.Dlms;
using Sergin.MeterMinder.Hosts.Connector;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
builder.AddServiceDefaults("connector");
builder.Services.ConfigureOpenTelemetryMeterProvider(metrics => metrics.AddMeter(OnlineDevices.MeterName));

// The Connector module, run as the "connector" system identity, with no task services: Hosts.All runs the tasks.
// The worker does not migrate; Hosts.All applies the cn migrations.
builder.AddConnectorWorker();
builder.AddConnectorListener();

return await builder.Build().RunForExitCodeAsync();
