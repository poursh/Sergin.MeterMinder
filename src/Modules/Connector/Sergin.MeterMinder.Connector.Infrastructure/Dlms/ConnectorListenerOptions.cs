using Microsoft.Extensions.Options;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// The listener meters dial into, bound from <c>Sergin:Connector</c>. The keys and the client system title are a meter
/// profile's and its connection settings', read per connection; only what applies before a meter is known stays here.
/// </summary>
public sealed class ConnectorListenerOptions
{
    public const string SectionName = "Sergin:Connector";

    public int Port { get; set; } = 4056;

    /// <summary>
    /// How long a new connection has to send its connectivity push before it is closed. A listener option, not a
    /// connection setting: until the push names the meter, there are no settings to read it from.
    /// </summary>
    public double IdentificationTimeoutSeconds { get; set; } = 10;

    /// <summary>How long to wait for a meter's reply to a request.</summary>
    public double ReceiveTimeoutSeconds { get; set; } = 30;
}

/// <summary>Names the offending key, so a bad setting fails start with a message that says what to fix.</summary>
internal sealed class ConnectorListenerOptionsValidator : IValidateOptions<ConnectorListenerOptions>
{
    public ValidateOptionsResult Validate(string? name, ConnectorListenerOptions options)
    {
        var failures = new List<string>();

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

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
