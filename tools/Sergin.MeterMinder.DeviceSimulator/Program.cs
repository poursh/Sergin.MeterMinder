using Microsoft.Extensions.Hosting;
using Sergin.MeterMinder.DeviceSimulator;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);
builder.Services.AddDeviceSimulator(builder.Configuration.GetSection(SimulatorOptions.SectionName));
await builder.Build().RunAsync();
