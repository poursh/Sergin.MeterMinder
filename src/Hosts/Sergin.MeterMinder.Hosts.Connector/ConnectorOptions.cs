using Microsoft.Extensions.Options;

namespace Sergin.MeterMinder.Hosts.Connector;

/// <summary>Bound from <c>Sergin:Connector</c>.</summary>
public sealed class ConnectorOptions
{
    public const string SectionName = "Sergin:Connector";

    public int Port { get; set; } = 4056;

    /// <summary>How long a new connection has to send its connectivity push before it is closed.</summary>
    public double IdentificationTimeoutSeconds { get; set; } = 10;

    /// <summary>How long to wait for a meter's reply to a request.</summary>
    public double ReceiveTimeoutSeconds { get; set; } = 30;

    /// <summary>The Connector's own system title: eight ASCII characters, as Sergin.Dlms takes it.</summary>
    public string ClientSystemTitle { get; set; } = string.Empty;

    /// <summary>Shared by every meter in the first version.</summary>
    public string AuthenticationKey { get; set; } = string.Empty;

    /// <summary>The global unicast encryption key, shared by every meter in the first version.</summary>
    public string EncryptionKey { get; set; } = string.Empty;
}

/// <summary>Names the offending key, so a bad setting fails start with a message that says what to fix.</summary>
internal sealed class ConnectorOptionsValidator : IValidateOptions<ConnectorOptions>
{
    public ValidateOptionsResult Validate(string? name, ConnectorOptions options)
    {
        var failures = new List<string>();

        if (options.Port is < 0 or > 65535)
        {
            failures.Add($"{ConnectorOptions.SectionName}:Port must be between 0 and 65535.");
        }

        if (options.IdentificationTimeoutSeconds <= 0)
        {
            failures.Add($"{ConnectorOptions.SectionName}:IdentificationTimeoutSeconds must be above zero.");
        }

        if (options.ReceiveTimeoutSeconds <= 0)
        {
            failures.Add($"{ConnectorOptions.SectionName}:ReceiveTimeoutSeconds must be above zero.");
        }

        if (options.ClientSystemTitle.Length != 8 || !options.ClientSystemTitle.All(char.IsAscii))
        {
            failures.Add($"{ConnectorOptions.SectionName}:ClientSystemTitle must be 8 ASCII characters.");
        }

        CheckKey(options.AuthenticationKey, "AuthenticationKey", failures);
        CheckKey(options.EncryptionKey, "EncryptionKey", failures);

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void CheckKey(string value, string key, List<string> failures)
    {
        if (value.Length != 32 || !value.All(char.IsAsciiHexDigit))
        {
            failures.Add($"{ConnectorOptions.SectionName}:{key} must be 32 hex characters.");
        }
    }
}
