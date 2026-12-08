using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.DeviceSimulator;

/// <summary>Bound from the <c>Simulator</c> section.</summary>
public sealed class SimulatorOptions
{
    public const string SectionName = "Simulator";

    public string ConnectorHost { get; set; } = "localhost";
    public int ConnectorPort { get; set; } = 4056;

    /// <summary>Meters dial in spread evenly across this window instead of all at the same instant.</summary>
    public double StartupSpreadSeconds { get; set; } = 10;

    /// <summary>How long a meter waits before redialling after its connection closes; ±50% jitter.</summary>
    public double RedialDelaySeconds { get; set; } = 5;

    public string StateFile { get; set; } = "simulator-state.json";

    public SimulatorSecurityOptions Security { get; set; } = new();
    public SimulatorMeterOptions Meters { get; set; } = new();
}

public sealed class SimulatorSecurityOptions
{
    public string AuthenticationKey { get; set; } = string.Empty;
    public string EncryptionKey { get; set; } = string.Empty;
    public string MasterKey { get; set; } = string.Empty;

    public MeterSecurity ToMeterSecurity()
        => new(Convert.FromHexString(AuthenticationKey), Convert.FromHexString(EncryptionKey), Convert.FromHexString(MasterKey));
}

/// <summary>A generated range of meters: serials <see cref="FirstSerial"/> onwards.</summary>
public sealed class SimulatorMeterOptions
{
    public int Count { get; set; } = 100;
    public uint FirstSerial { get; set; } = 10_000_001;
    public string Manufacturer { get; set; } = "SRG";
    public int ManufacturerNumber { get; set; } = 90;
    public MeterType Type { get; set; } = MeterType.SinglePhase;
    public byte FunctionType { get; set; } = 7;
    public int ProductionYear { get; set; } = 2026;
    public double LoadWatts { get; set; } = 1000;
}

/// <summary>Names the offending key, so a bad setting fails start with a message that says what to fix.</summary>
internal sealed class SimulatorOptionsValidator : IValidateOptions<SimulatorOptions>
{
    public ValidateOptionsResult Validate(string? name, SimulatorOptions options)
    {
        var failures = new List<string>();

        CheckKey(options.Security.AuthenticationKey, "AuthenticationKey", failures);
        CheckKey(options.Security.EncryptionKey, "EncryptionKey", failures);
        CheckKey(options.Security.MasterKey, "MasterKey", failures);

        if (string.IsNullOrWhiteSpace(options.ConnectorHost))
        {
            failures.Add("Simulator:ConnectorHost is required.");
        }

        if (options.ConnectorPort is < 1 or > 65535)
        {
            failures.Add("Simulator:ConnectorPort must be between 1 and 65535.");
        }

        if (options.Meters.Count < 1)
        {
            failures.Add("Simulator:Meters:Count must be at least 1.");
        }

        if (options.Meters.FirstSerial + (uint)Math.Max(options.Meters.Count - 1, 0) > MeterIdentity.MaxSerial)
        {
            failures.Add($"Simulator:Meters:FirstSerial plus Count must stay at or below {MeterIdentity.MaxSerial}.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void CheckKey(string value, string key, List<string> failures)
    {
        if (value.Length != 32 || !value.All(char.IsAsciiHexDigit))
        {
            failures.Add($"Simulator:Security:{key} must be 32 hex characters.");
        }
    }
}
