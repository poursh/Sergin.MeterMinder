using OpenTelemetry.Metrics;
using Sergin.MeterMinder.Connector;
using Sergin.MeterMinder.Connector.Infrastructure.Dlms;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
builder.AddServiceDefaults("connector");
builder.Services.ConfigureOpenTelemetryMeterProvider(metrics => metrics.AddMeter(OnlineDevices.MeterName));

// The Connector module, run as the "connector" system identity: its device profiles, outbox and Data Protection key ring.
// The worker does not migrate; Hosts.All applies the cn migrations.
builder.AddSerginWorker([new ConnectorModule()], "connector");
builder.AddConnectorListener();

await builder.Build().RunAsync();
