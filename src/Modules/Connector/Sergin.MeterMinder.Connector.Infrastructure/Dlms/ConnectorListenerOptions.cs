using System.Net;
using Microsoft.Extensions.Options;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// The listener meters dial into, bound from <c>Sergin:Connector</c>. The keys and the client system title are a meter
/// profile's and its connection profile's, read per connection; only what applies before a meter is known stays here.
/// </summary>
public sealed class ConnectorListenerOptions
{
    public const string SectionName = "Sergin:Connector";

    /// <summary>One year.</summary>
    internal const int MaxGatewayMeterReadAgeHours = 8760;

    /// <summary>One day.</summary>
    internal const int MaxGatewayMeterCheckMinutes = 1440;

    /// <summary>
    /// The local IP address to listen on. The default takes connections from this machine only. Meters on a network need the
    /// address of the interface they dial, or <c>0.0.0.0</c> for all of them; the container image sets <c>0.0.0.0</c>.
    /// </summary>
    public string ListenAddress { get; set; } = "127.0.0.1";

    public int Port { get; set; } = 4056;

    /// <summary>
    /// How long a new connection has to send its connectivity push before it is closed. A listener option, not a
    /// connection setting: until the push names the meter, there are no settings to read it from.
    /// </summary>
    public double IdentificationTimeoutSeconds { get; set; } = 10;

    /// <summary>How long to wait for a meter's reply to a request.</summary>
    public double ReceiveTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// How long start waits for Hosts.All to apply the cn migrations before it fails. Zero (the default) fails at once;
    /// Development sets a wait, since a debugger launch starts both hosts together and restarts neither.
    /// </summary>
    public double SchemaWaitSeconds { get; set; }

    /// <summary>A meter behind a gateway (DCU) is read when it was never read, or last read longer ago than this.</summary>
    public double GatewayMeterReadAgeHours { get; set; } = 24;

    /// <summary>How often a connected gateway's meters are looked through for ones to read.</summary>
    public double GatewayMeterCheckMinutes { get; set; } = 15;

    /// <summary>The second listener, for Goldcard DCUs. It shares the two timeouts above.</summary>
    public GoldcardListenerOptions Goldcard { get; set; } = new();
}

/// <summary>
/// The listener Goldcard DCUs dial into. Whoever reaches it and knows a DCU's number is sent that DCU's password in clear, so it
/// is off by default, and belongs on a private network or VPN only.
/// </summary>
public sealed class GoldcardListenerOptions
{
    public bool Enabled { get; set; }

    /// <summary>As <see cref="ConnectorListenerOptions.ListenAddress"/>.</summary>
    public string ListenAddress { get; set; } = "127.0.0.1";

    public int Port { get; set; } = 4059;
}

/// <summary>Names the offending key, so a bad setting fails start with a message that says what to fix.</summary>
internal sealed class ConnectorListenerOptionsValidator : IValidateOptions<ConnectorListenerOptions>
{
    public ValidateOptionsResult Validate(string? name, ConnectorListenerOptions options)
    {
        var failures = new List<string>();

        if (!IPAddress.TryParse(options.ListenAddress, out _))
        {
            failures.Add($"{ConnectorListenerOptions.SectionName}:ListenAddress must be an IP address, such as 127.0.0.1 or 0.0.0.0.");
        }

        if (options.Port is < 0 or > 65535)
        {
            failures.Add($"{ConnectorListenerOptions.SectionName}:Port must be between 0 and 65535.");
        }

        if (options.IdentificationTimeoutSeconds <= 0)
        {
            failures.Add($"{ConnectorListenerOptions.SectionName}:IdentificationTimeoutSeconds must be above zero.");
        }

        if (options.ReceiveTimeoutSeconds <= 0)
        {
            failures.Add($"{ConnectorListenerOptions.SectionName}:ReceiveTimeoutSeconds must be above zero.");
        }

        if (options.SchemaWaitSeconds < 0)
        {
            failures.Add($"{ConnectorListenerOptions.SectionName}:SchemaWaitSeconds must not be negative.");
        }

        // Written so that NaN fails too.
        if (options.GatewayMeterReadAgeHours is not (> 0 and <= ConnectorListenerOptions.MaxGatewayMeterReadAgeHours))
        {
            failures.Add(
                $"{ConnectorListenerOptions.SectionName}:GatewayMeterReadAgeHours must be above zero and at most {ConnectorListenerOptions.MaxGatewayMeterReadAgeHours}.");
        }

        if (options.GatewayMeterCheckMinutes is not (> 0 and <= ConnectorListenerOptions.MaxGatewayMeterCheckMinutes))
        {
            failures.Add(
                $"{ConnectorListenerOptions.SectionName}:GatewayMeterCheckMinutes must be above zero and at most {ConnectorListenerOptions.MaxGatewayMeterCheckMinutes}.");
        }

        if (options.Goldcard.Enabled)
        {
            CheckGoldcard(options, failures);
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void CheckGoldcard(ConnectorListenerOptions options, List<string> failures)
    {
        const string section = $"{ConnectorListenerOptions.SectionName}:{nameof(ConnectorListenerOptions.Goldcard)}";

        if (!IPAddress.TryParse(options.Goldcard.ListenAddress, out _))
        {
            failures.Add($"{section}:ListenAddress must be an IP address, such as 127.0.0.1 or 0.0.0.0.");
        }

        if (options.Goldcard.Port is < 0 or > 65535)
        {
            failures.Add($"{section}:Port must be between 0 and 65535.");
        }

        // 0 takes any free port, so two of them never meet.
        if (options.Goldcard.Port != 0 && options.Goldcard.Port == options.Port)
        {
            failures.Add($"{section}:Port must differ from {ConnectorListenerOptions.SectionName}:Port.");
        }
    }
}
