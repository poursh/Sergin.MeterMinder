using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Sergin.Dlms.Server;
using Sergin.Dlms.Server.Hosting.DependencyInjection;
using Sergin.Dlms.Server.Hosting.DlmsService.DependencyInjection;
using Sergin.Dlms.Server.Hosting.DlmsService.Interfaces;
using Sergin.SharedKernel.Application.Times;
using Sergin.SharedKernel.Infrastructure.Times;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

public static class ConnectorListenerExtensions
{
    /// <summary>
    /// The listener meters dial into, with push identification against the meter profiles in <c>cn</c>. Configured from
    /// <c>Sergin:Connector</c>. The profiles are read through <see cref="IMeterDirectory"/>; one registered before this call
    /// (an in-memory one in a test) is kept, otherwise the module's database is.
    /// </summary>
    public static IHostApplicationBuilder AddConnectorListener(this IHostApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        IConfigurationSection section = builder.Configuration.GetSection(ConnectorListenerOptions.SectionName);
        builder.Services.AddOptions<ConnectorListenerOptions>().Bind(section).ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<ConnectorListenerOptions>, ConnectorListenerOptionsValidator>();

        // The listener is built from these values before the container exists; ValidateOnStart still guards them.
        ConnectorListenerOptions options = section.Get<ConnectorListenerOptions>() ?? new ConnectorListenerOptions();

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

        builder.Services.TryAddSingleton<IMeterDirectory, EfMeterDirectory>();
        builder.Services.TryAddSingleton<IDateTimeProvider, DefaultDateTimeProvider>();
        builder.Services.AddSingleton<IdentifiedMeters>();
        builder.Services.AddSingleton<OnlineMeters>();
        builder.Services.AddSingleton<IDeviceConnectedHandler, FirstContactReader>();

        return builder;
    }
}
