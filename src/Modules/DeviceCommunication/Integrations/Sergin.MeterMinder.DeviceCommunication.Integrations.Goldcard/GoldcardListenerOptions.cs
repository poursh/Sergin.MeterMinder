using System.Net;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

namespace Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;

/// <summary>
/// The listener Goldcard DCUs dial into. Whoever reaches it and knows a DCU's number is sent that DCU's password in clear, so it
/// is off by default, and belongs on a private network or VPN only. It shares the two timeouts of <see cref="ConnectorListenerOptions"/>.
/// </summary>
public sealed class GoldcardListenerOptions
{
    public const string SectionName = $"{ConnectorListenerOptions.SectionName}:Goldcard";

    public bool Enabled { get; set; }

    /// <summary>As <see cref="ConnectorListenerOptions.ListenAddress"/>.</summary>
    public string ListenAddress { get; set; } = "127.0.0.1";

    public int Port { get; set; } = 4059;
}

/// <summary>Names the offending key, so a bad setting fails start with a message that says what to fix. A listener that is off is not checked.</summary>
internal sealed class GoldcardListenerOptionsValidator(IOptions<ConnectorListenerOptions> meters) : IValidateOptions<GoldcardListenerOptions>
{
    public ValidateOptionsResult Validate(string? name, GoldcardListenerOptions options)
    {
        if (!options.Enabled)
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();

        if (!IPAddress.TryParse(options.ListenAddress, out _))
        {
            failures.Add($"{GoldcardListenerOptions.SectionName}:ListenAddress must be an IP address, such as 127.0.0.1 or 0.0.0.0.");
        }

        if (options.Port is < 0 or > 65535)
        {
            failures.Add($"{GoldcardListenerOptions.SectionName}:Port must be between 0 and 65535.");
        }

        // 0 takes any free port, so two of them never meet.
        if (options.Port != 0 && options.Port == meters.Value.Port)
        {
            failures.Add($"{GoldcardListenerOptions.SectionName}:Port must differ from {ConnectorListenerOptions.SectionName}:Port.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
