using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Sergin.Dlms.Server;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

namespace Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;

public static class GoldcardListenerExtensions
{
    /// <summary>
    /// The listener for Goldcard DCUs, which log in with their number. Configured from <c>Sergin:Connector:Goldcard</c>; it opens no
    /// port unless <see cref="GoldcardListenerOptions.Enabled"/> is set.
    /// </summary>
    public static ConnectorListenerBuilder AddGoldcard(this ConnectorListenerBuilder listeners)
    {
        ArgumentNullException.ThrowIfNull(listeners);

        IConfigurationSection section = listeners.Host.Configuration.GetSection(GoldcardListenerOptions.SectionName);
        listeners.Host.Services.AddOptions<GoldcardListenerOptions>().Bind(section).ValidateOnStart();
        listeners.Host.Services.AddSingleton<IValidateOptions<GoldcardListenerOptions>, GoldcardListenerOptionsValidator>();

        // The listener is built from these values before the container exists; ValidateOnStart still guards them.
        GoldcardListenerOptions options = section.Get<GoldcardListenerOptions>() ?? new GoldcardListenerOptions();
        if (!options.Enabled)
        {
            return listeners;
        }

        return listeners.AddListener<GoldcardLoginIdentifierProvider>(
            new SerginDlmsServerConfiguration
            {
                Name = "goldcard",
                ListenAddress = ConnectorListenerBuilder.AddressOf(options.ListenAddress),
                Port = options.Port,
                ReceiveTimeout = listeners.ReceiveTimeoutMilliseconds,
                IsUnsolicitedFrame = GoldcardFrames.IsUnsolicited,

                // A DCU's login and heartbeat may declare fewer bytes than they carry.
                SkipToNextFrame = true,

                // Its answers have no prefix, so without this the next request would take the late answer of the one before.
                MatchAnswers = true,
            });
    }
}
