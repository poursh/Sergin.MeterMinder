using Microsoft.Extensions.Options;

namespace Sergin.MeterMinder.Connector.Application.CosemRequests;

/// <summary>
/// How long a COSEM task waits for the Connector, bound from <c>Sergin:Connector:Cosem</c> and validated on start.
/// </summary>
public sealed class CosemOptions
{
    public const string SectionName = "Sergin:Connector:Cosem";

    /// <summary>A request no Connector claimed within this time, counted from when it was queued, expires as "not connected".</summary>
    public int UnclaimedSeconds { get; set; } = 30;

    /// <summary>The task re-reads its request at least this often, in case a result notification was lost.</summary>
    public int PollSeconds { get; set; } = 5;

    /// <summary>
    /// Added to the connection profile's response timeout: a claimed request with no result after both, counted from the
    /// claim, fails as "the Connector stopped answering".
    /// </summary>
    public int ClaimedGraceSeconds { get; set; } = 30;
}

/// <summary>Names the offending key, so a bad setting fails start with a message that says what to fix.</summary>
internal sealed class CosemOptionsValidator : IValidateOptions<CosemOptions>
{
    public ValidateOptionsResult Validate(string? name, CosemOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();

        if (options.UnclaimedSeconds <= 0)
        {
            failures.Add($"{CosemOptions.SectionName}:UnclaimedSeconds must be above zero.");
        }

        if (options.PollSeconds <= 0)
        {
            failures.Add($"{CosemOptions.SectionName}:PollSeconds must be above zero.");
        }

        if (options.ClaimedGraceSeconds < 0)
        {
            failures.Add($"{CosemOptions.SectionName}:ClaimedGraceSeconds must not be negative.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
