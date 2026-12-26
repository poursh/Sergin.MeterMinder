using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sergin.Dlms.Server;
using Sergin.Dlms.Server.Hosting.DependencyInjection;
using Sergin.Dlms.Server.Hosting.DlmsService.DependencyInjection;
using Sergin.Dlms.Server.Hosting.DlmsService.Interfaces;
using Sergin.MeterMinder.Connector.Application.CosemRequests;
using Sergin.MeterMinder.Connector.Infrastructure.CosemRequests;
using Sergin.MeterMinder.Connector.Infrastructure.DeviceModelProfiles;
using Sergin.SharedKernel.Application.Times;
using Sergin.SharedKernel.Infrastructure.Times;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

public static class ConnectorListenerExtensions
{
    /// <summary>
    /// The listener meters dial into, with push identification against the device profiles in <c>cn</c>, and when it is enabled a
    /// second one for Goldcard DCUs, which log in with their number. Configured from <c>Sergin:Connector</c>.
    /// The profiles are read through <see cref="IDeviceDirectory"/>; one registered before this call
    /// (an in-memory one in a test) is kept, otherwise the module's database is. The operator's COSEM requests are claimed and
    /// sent by <see cref="CosemRequestWorker"/>, from the <see cref="ICosemRequestQueue"/> registered before this call, else from
    /// <c>cn.cosem_request</c> over <c>Sergin:ConnectionStrings:Database</c>. <see cref="DevicePresenceWriter"/> writes which devices are
    /// connected, to the <see cref="IDevicePresenceStore"/> registered before this call, else to <c>cn.device_presence</c>.
    /// </summary>
    /// <param name="listeners">Adds the integrations' own listeners, after the meters' one.</param>
    public static IHostApplicationBuilder AddConnectorListener(this IHostApplicationBuilder builder, Action<ConnectorListenerBuilder>? listeners = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        IConfigurationSection section = builder.Configuration.GetSection(ConnectorListenerOptions.SectionName);
        builder.Services.AddOptions<ConnectorListenerOptions>().Bind(section).ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<ConnectorListenerOptions>, ConnectorListenerOptionsValidator>();

        // The database's directory unless a test registered its own. Only then is there a database to check and to seed: these
        // hosted services run before the listener's own, in the order they are added.
        if (!builder.Services.Any(service => service.ServiceType == typeof(IDeviceDirectory)))
        {
            builder.Services.AddHostedService<ConnectorSchemaCheck>();
            builder.Services.AddHostedService<DeviceStandardsCheck>();
            AddDevelopmentSeed(builder);
        }

        // The listener is built from these values before the container exists; ValidateOnStart still guards them.
        ConnectorListenerOptions options = section.Get<ConnectorListenerOptions>() ?? new ConnectorListenerOptions();

        var added = new ConnectorListenerBuilder(builder, (int)TimeSpan.FromSeconds(options.ReceiveTimeoutSeconds).TotalMilliseconds);
        listeners?.Invoke(added);

        builder.Services
            .AddSergin(builder.Configuration)
            .AddDlmsService<ConnectorDeviceConfigurationProvider>(servers => AddListeners(servers, options, added));

        builder.Services.TryAddSingleton<IDeviceDirectory, EfDeviceDirectory>();
        builder.Services.TryAddSingleton<IDateTimeProvider, DefaultDateTimeProvider>();
        builder.Services.AddSingleton<IdentifiedDevices>();
        builder.Services.AddSingleton<OnlineDevices>();
        builder.Services.AddSingleton<MeterSessions>();
        builder.Services.AddSingleton<GatewayInvokeIds>();
        builder.Services.AddSingleton<MeterReader>();
        builder.Services.AddSingleton<IDeviceConnectedHandler, FirstContactReader>();
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<GatewayMeterReads>();

        // The unclaimed window is the task side's own setting (Sergin:Connector:Cosem): a row past it is never claimed.
        builder.Services.TryAddSingleton<ICosemRequestQueue>(services => new CosemRequestQueue(
            services.GetRequiredService<IConfiguration>().GetSection("Sergin").GetConnectionString("Database")
                ?? throw new InvalidOperationException("Connection string 'Sergin:ConnectionStrings:Database' is not configured."),
            TimeSpan.FromSeconds(
                (services.GetRequiredService<IConfiguration>().GetSection(CosemOptions.SectionName).Get<CosemOptions>() ?? new CosemOptions())
                    .UnclaimedSeconds),
            services.GetRequiredService<ILogger<CosemRequestQueue>>()));
        builder.Services.TryAddSingleton<IObjectListStore>(services => new ObjectListStore(
            services.GetRequiredService<IConfiguration>().GetSection("Sergin").GetConnectionString("Database")
                ?? throw new InvalidOperationException("Connection string 'Sergin:ConnectionStrings:Database' is not configured.")));
        builder.Services.TryAddSingleton<ICosemRequestSender, CosemRequestSender>();
        builder.Services.AddHostedService<CosemRequestWorker>();

        // Last, so it stops first: the pages stop showing this Connector's devices before the shutdown closes their sockets.
        builder.Services.TryAddSingleton<IDevicePresenceStore>(services => new DevicePresenceStore(
            services.GetRequiredService<IConfiguration>().GetSection("Sergin").GetConnectionString("Database")
                ?? throw new InvalidOperationException("Connection string 'Sergin:ConnectionStrings:Database' is not configured.")));
        builder.Services.AddHostedService<DevicePresenceWriter>();

        return builder;
    }

    private static void AddListeners(SerginDlmsServiceBuilder servers, ConnectorListenerOptions options, ConnectorListenerBuilder added)
    {
        servers.AddServer<ConnectivityPushIdentifierProvider>(
            new SerginDlmsServerConfiguration
            {
                Name = "meters",
                ListenAddress = ConnectorListenerBuilder.AddressOf(options.ListenAddress),
                Port = options.Port,
                ReceiveTimeout = added.ReceiveTimeoutMilliseconds,
                IsUnsolicitedFrame = ConnectorFrames.IsPush,
            });

        added.AddTo(servers);

        if (!options.Goldcard.Enabled)
        {
            return;
        }

        servers.AddServer<GoldcardLoginIdentifierProvider>(
            new SerginDlmsServerConfiguration
            {
                Name = "goldcard",
                ListenAddress = ConnectorListenerBuilder.AddressOf(options.Goldcard.ListenAddress),
                Port = options.Goldcard.Port,
                ReceiveTimeout = added.ReceiveTimeoutMilliseconds,
                IsUnsolicitedFrame = GoldcardFrames.IsUnsolicited,

                // A DCU's login and heartbeat may declare fewer bytes than they carry.
                SkipToNextFrame = true,

                // Its answers have no prefix, so without this the next request would take the late answer of the one before.
                MatchAnswers = true,
            });
    }

    // Development only, and only with a Count above zero: ready profiles for the simulator's names (appsettings.Development.json).
    private static void AddDevelopmentSeed(IHostApplicationBuilder builder)
    {
        IConfigurationSection seed = builder.Configuration.GetSection(ConnectorDevSeedOptions.SectionName);
        if (!builder.Environment.IsDevelopment() || seed.GetValue<int>(nameof(ConnectorDevSeedOptions.Count)) <= 0)
        {
            return;
        }

        builder.Services.AddOptions<ConnectorDevSeedOptions>().Bind(seed).ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<ConnectorDevSeedOptions>, ConnectorDevSeedOptionsValidator>();
        builder.Services.AddHostedService<ConnectorDevSeeder>();
    }
}
