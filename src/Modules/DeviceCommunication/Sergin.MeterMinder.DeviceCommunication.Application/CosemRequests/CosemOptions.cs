using Microsoft.Extensions.Options;

namespace Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;

/// <summary>
/// How long a COSEM task waits for the Connector, bound from <c>Sergin:Connector:Cosem</c> and validated on start.
/// </summary>
public sealed class CosemOptions
{
    public const string SectionName = "Sergin:Connector:Cosem";

    /// <summary>
    /// How often the Connector gives a sign of life to the requests that wait for a gateway connected to it, or run through it, in
    /// seconds. Not a setting: both hosts count on it.
    /// </summary>
    public const int TouchSeconds = 5;

    /// <summary>The least <see cref="UnclaimedSeconds"/>: one late or lost sign of life must not expire a request.</summary>
    public const int MinUnclaimedSeconds = 2 * TouchSeconds;

    /// <summary>A request no Connector claimed within this time, counted from when it was queued or last given a sign of life, expires as "not connected". At least <see cref="MinUnclaimedSeconds"/>.</summary>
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

        if (options.UnclaimedSeconds < CosemOptions.MinUnclaimedSeconds)
        {
            failures.Add($"{CosemOptions.SectionName}:UnclaimedSeconds must be at least {CosemOptions.MinUnclaimedSeconds}.");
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
