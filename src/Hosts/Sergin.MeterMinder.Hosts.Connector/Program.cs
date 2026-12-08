using OpenTelemetry.Metrics;
using Sergin.MeterMinder.Hosts.Connector;
using Sergin.MeterMinder.Hosts.Connector.Reading;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
builder.AddServiceDefaults("connector");
builder.Services.ConfigureOpenTelemetryMeterProvider(metrics => metrics.AddMeter(OnlineMeters.MeterName));
builder.AddSerginConnector();
await builder.Build().RunAsync();
