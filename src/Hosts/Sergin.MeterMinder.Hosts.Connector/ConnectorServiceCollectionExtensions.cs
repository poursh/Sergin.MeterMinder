using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Sergin.Dlms.Server;
using Sergin.Dlms.Server.Hosting.DependencyInjection;
using Sergin.Dlms.Server.Hosting.DlmsService.DependencyInjection;
using Sergin.Dlms.Server.Hosting.DlmsService.Interfaces;
using Sergin.MeterMinder.Hosts.Connector.Identification;
using Sergin.MeterMinder.Hosts.Connector.Reading;

namespace Sergin.MeterMinder.Hosts.Connector;

public static class ConnectorServiceCollectionExtensions
{
    /// <summary>The listener meters dial into, with push identification. Configured from <c>Sergin:Connector</c>.</summary>
    public static IHostApplicationBuilder AddSerginConnector(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        IConfigurationSection section = builder.Configuration.GetSection(ConnectorOptions.SectionName);
        builder.Services.AddOptions<ConnectorOptions>().Bind(section).ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<ConnectorOptions>, ConnectorOptionsValidator>();

        // The listener is built from these values before the container exists; ValidateOnStart still guards them.
        ConnectorOptions options = section.Get<ConnectorOptions>() ?? new ConnectorOptions();

        builder.Services
            .AddSergin(builder.Configuration)
            .AddDlmsService<ConnectorDeviceConfigurationProvider>(servers => servers.AddServer<ConnectivityPushIdentifierProvider>(
                new SerginDlmsServerConfiguration
                {
                    Name = "meters",
                    Port = options.Port,
                    ReceiveTimeout = (int)TimeSpan.FromSeconds(options.ReceiveTimeoutSeconds).TotalMilliseconds,
                    IsUnsolicitedFrame = ConnectorFrames.IsPush,
                }));

        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<OnlineMeters>();
        builder.Services.AddSingleton<PushCounters>();
        builder.Services.AddSingleton<IDeviceConnectedHandler, FirstContactReader>();

        return builder;
    }
}
