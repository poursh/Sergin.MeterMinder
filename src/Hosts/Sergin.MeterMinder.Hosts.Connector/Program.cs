using Sergin.MeterMinder.Hosts.Connector;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
builder.AddServiceDefaults("connector");
builder.AddSerginConnector();
await builder.Build().RunAsync();
