using System.Globalization;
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

    /// <summary>
    /// What every meter answers for its active firmware identifier (class 1, <c>1-0:0.2.0.255</c>). Empty leaves the object
    /// out of the meters, so they refuse a Get of it.
    /// </summary>
    public string FirmwareVersion { get; set; } = SimulatedMeterServer.DefaultFirmwareVersion;

    /// <summary>
    /// The share (0 to 1) of meters that answer <see cref="MismatchVersion"/> instead, the first ones by serial, so a firmware
    /// mismatch can be shown in development. 0 leaves every meter on <see cref="FirmwareVersion"/>.
    /// </summary>
    public double MismatchShare { get; set; }

    /// <summary>What the mismatching meters answer.</summary>
    public string MismatchVersion { get; set; } = "0.9.0";

    /// <summary>
    /// The share (0 to 1) of meters whose object list differs from the others', the last ones by serial so they do not overlap
    /// <see cref="MismatchShare"/>: they leave out <c>1/0-0:96.1.5.255</c> and list <c>1/0-0:96.1.4.255</c> in version 1, so the
    /// Differs state can be shown in development.
    /// </summary>
    public double ObjectListMismatchShare { get; set; }

    /// <summary>
    /// The share (0 to 1) of meters that use the freedom the standards give them, the first ones after <see cref="MismatchShare"/>:
    /// their buffers take by-range access only, their load profile leaves out what follows from the row before, and a remote
    /// reconnect only arms them (control mode 1). Nobody pushes their button, so they stay disconnected.
    /// </summary>
    public double DemandingShare { get; set; }

    public SimulatorSecurityOptions Security { get; set; } = new();
    public SimulatorMeterOptions Meters { get; set; } = new();
    public SimulatorGatewayOptions Gateways { get; set; } = new();
    public SimulatorGoldcardOptions GoldcardGateways { get; set; } = new();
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

/// <summary>
/// Gateways (DCUs), each with its own socket and its own meters behind it. The meters are extra: <see cref="SimulatorMeterOptions"/>
/// still dial in themselves. Manufacturer, function type, year and load come from there, and so does the type of the meters.
/// </summary>
public sealed class SimulatorGatewayOptions
{
    public int Count { get; set; }

    /// <summary>The gateways' own serials start here.</summary>
    public uint FirstSerial { get; set; } = 1;

    public int MetersPerGateway { get; set; } = 5;

    /// <summary>The serials of the meters behind the gateways start here: the first gateway takes the first <see cref="MetersPerGateway"/>, and so on.</summary>
    public uint FirstMeterSerial { get; set; } = 10_001_001;

    /// <summary>
    /// How long each frame to a meter behind a gateway takes. The gateway's own answers are not delayed, except with
    /// <see cref="PushMetersDuringReads"/>: then each of them first waits for the turn of the first meter.
    /// </summary>
    public int ResponseDelayMilliseconds { get; set; }

    /// <summary>The first n meters of each gateway never answer.</summary>
    public int SilentMeters { get; set; }

    /// <summary>On every connection, the gateway forwards the connectivity push of its first meter before it sends its own pushes.</summary>
    public bool PushMetersFirst { get; set; }

    /// <summary>
    /// The gateway forwards a connectivity push of its first meter before each answer to a request for itself, so a push
    /// arrives while the Connector waits for that answer.
    /// </summary>
    public bool PushMetersDuringReads { get; set; }
}

/// <summary>
/// Goldcard gateways (DCUs), each with its own socket to the Connector's second listener and its own meters behind it. They are
/// extra, and their state is not kept across a restart. Their meters take the load from <see cref="SimulatorMeterOptions"/>.
/// </summary>
public sealed class SimulatorGoldcardOptions
{
    public int Count { get; set; }

    /// <summary>The port of the Goldcard listener, at <see cref="SimulatorOptions.ConnectorHost"/>.</summary>
    public int ConnectorPort { get; set; } = 4059;

    /// <summary>The gateways' numbers start here: <c>GCED90000005</c>.</summary>
    public uint FirstNumber { get; set; } = 90_000_005;

    public int MetersPerGateway { get; set; } = 3;

    /// <summary>The numbers of the meters behind the gateways start here: the first gateway takes the first <see cref="MetersPerGateway"/>, and so on.</summary>
    public long FirstMeterNumber { get; set; } = 175_800_006_421;

    /// <summary>What every gateway takes at the sign-in: the example of the vendor document, a test value only.</summary>
    public string Password { get; set; } = "12345678";

    public double HeartbeatSeconds { get; set; } = 30;

    /// <summary>The login and the heartbeat declare fewer bytes than they carry, as in the vendor document.</summary>
    public bool ShortLengths { get; set; } = true;

    /// <summary>A gateway sends a heartbeat before each answer, so one arrives while the Connector waits.</summary>
    public bool HeartbeatDuringReads { get; set; }

    /// <summary>A gateway sends a push of its first meter before each answer, and again at each heartbeat until it is confirmed.</summary>
    public bool PushDuringReads { get; set; }

    /// <summary>The first n meters of each gateway never answer.</summary>
    public int SilentMeters { get; set; }

    /// <summary>
    /// How long each answer takes, the gateway's own ones included. A sign-in and a release are answered at once. Read for each
    /// answer, so it may change while a gateway is connected.
    /// </summary>
    public int ResponseDelayMilliseconds { get; set; }
}

/// <summary>Names the offending key, so a bad setting fails start with a message that says what to fix.</summary>
internal sealed class SimulatorOptionsValidator : IValidateOptions<SimulatorOptions>
{
    private const int MaxPasswordLength = 32;
    private const double MinHeartbeatSeconds = 0.001;
    private const double MaxHeartbeatSeconds = 86_400;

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

        if (options.MismatchShare is < 0 or > 1 || double.IsNaN(options.MismatchShare))
        {
            failures.Add("Simulator:MismatchShare must be between 0 and 1.");
        }

        if (options.MismatchShare > 0 && string.IsNullOrWhiteSpace(options.MismatchVersion))
        {
            failures.Add("Simulator:MismatchVersion is required when MismatchShare is above 0.");
        }

        if (options.ObjectListMismatchShare is < 0 or > 1 || double.IsNaN(options.ObjectListMismatchShare))
        {
            failures.Add("Simulator:ObjectListMismatchShare must be between 0 and 1.");
        }

        if (options.DemandingShare is < 0 or > 1 || double.IsNaN(options.DemandingShare))
        {
            failures.Add("Simulator:DemandingShare must be between 0 and 1.");
        }

        if (options.Meters.Count < (options.Gateways.Count > 0 || options.GoldcardGateways.Count > 0 ? 0 : 1))
        {
            failures.Add("Simulator:Meters:Count must be at least 1, or 0 when Simulator:Gateways:Count or Simulator:GoldcardGateways:Count is above 0.");
        }

        if (options.Meters.FirstSerial + (uint)Math.Max(options.Meters.Count - 1, 0) > MeterIdentity.MaxSerial)
        {
            failures.Add($"Simulator:Meters:FirstSerial plus Count must stay at or below {MeterIdentity.MaxSerial}.");
        }

        CheckGateways(options, failures);
        CheckGoldcardGateways(options.GoldcardGateways, failures);

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void CheckGateways(SimulatorOptions options, List<string> failures)
    {
        SimulatorGatewayOptions gateways = options.Gateways;
        int before = failures.Count;
        CheckNotNegative(gateways.Count, nameof(gateways.Count), failures);
        CheckNotNegative(gateways.MetersPerGateway, nameof(gateways.MetersPerGateway), failures);
        CheckNotNegative(gateways.ResponseDelayMilliseconds, nameof(gateways.ResponseDelayMilliseconds), failures);
        CheckNotNegative(gateways.SilentMeters, nameof(gateways.SilentMeters), failures);
        if (gateways.Count == 0 || failures.Count > before)
        {
            return;
        }

        // The state file knows a device by its serial alone, so no two devices may share one.
        var direct = new SerialRange(options.Meters.FirstSerial, options.Meters.Count);
        var own = new SerialRange(gateways.FirstSerial, gateways.Count);
        var behind = new SerialRange(gateways.FirstMeterSerial, (long)gateways.Count * gateways.MetersPerGateway);

        if (own.End > MeterIdentity.MaxSerial + 1L || own.Overlaps(direct) || own.Overlaps(behind))
        {
            failures.Add($"Simulator:Gateways:FirstSerial plus Count must stay at or below {MeterIdentity.MaxSerial} and share no serial with the meters.");
        }

        if (behind.End > MeterIdentity.MaxSerial + 1L || behind.Overlaps(direct))
        {
            failures.Add($"Simulator:Gateways:FirstMeterSerial plus all meters behind gateways must stay at or below {MeterIdentity.MaxSerial} and share no serial with Simulator:Meters.");
        }
    }

    private static void CheckGoldcardGateways(SimulatorGoldcardOptions goldcard, List<string> failures)
    {
        const string section = nameof(SimulatorOptions.GoldcardGateways);
        CheckNotNegative(goldcard.Count, nameof(goldcard.Count), failures, section);
        CheckNotNegative(goldcard.MetersPerGateway, nameof(goldcard.MetersPerGateway), failures, section);
        CheckNotNegative(goldcard.FirstMeterNumber, nameof(goldcard.FirstMeterNumber), failures, section);
        CheckNotNegative(goldcard.SilentMeters, nameof(goldcard.SilentMeters), failures, section);
        CheckNotNegative(goldcard.ResponseDelayMilliseconds, nameof(goldcard.ResponseDelayMilliseconds), failures, section);

        if (goldcard.ConnectorPort is < 1 or > 65535)
        {
            failures.Add("Simulator:GoldcardGateways:ConnectorPort must be between 1 and 65535.");
        }

        if (goldcard.Password.Length is < 1 or > MaxPasswordLength || !goldcard.Password.All(character => character is >= ' ' and <= '~'))
        {
            failures.Add($"Simulator:GoldcardGateways:Password must be 1 to {MaxPasswordLength} printable ASCII characters.");
        }

        if (goldcard.HeartbeatSeconds is not (>= MinHeartbeatSeconds and <= MaxHeartbeatSeconds))
        {
            failures.Add(string.Create(
                CultureInfo.InvariantCulture, $"Simulator:GoldcardGateways:HeartbeatSeconds must be between {MinHeartbeatSeconds} and {MaxHeartbeatSeconds}."));
        }
    }

    private static void CheckNotNegative(long value, string key, List<string> failures, string section = nameof(SimulatorOptions.Gateways))
    {
        if (value < 0)
        {
            failures.Add($"Simulator:{section}:{key} must not be negative.");
        }
    }

    private readonly record struct SerialRange(long First, long Count)
    {
        /// <summary>The first serial after the range.</summary>
        public long End => First + Count;

        public bool Overlaps(SerialRange other) => Math.Max(First, other.First) < Math.Min(End, other.End);
    }

    private static void CheckKey(string value, string key, List<string> failures)
    {
        if (value.Length != 32 || !value.All(char.IsAsciiHexDigit))
        {
            failures.Add($"Simulator:Security:{key} must be 32 hex characters.");
        }
    }
}
