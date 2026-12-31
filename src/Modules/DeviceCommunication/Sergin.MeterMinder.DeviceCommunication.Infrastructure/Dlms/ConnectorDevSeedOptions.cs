using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// The Development seed, bound from <c>Sergin:Connector:DevSeed</c>: Ready device profiles named <see cref="NamePrefix"/> plus
/// the serials <see cref="FirstSerial"/> to <see cref="FirstSerial"/> + <see cref="Count"/> - 1, so a simulator with the same
/// settings is identified without anyone entering keys. Off (<see cref="Count"/> 0) by default, and never run outside Development.
/// </summary>
public sealed class ConnectorDevSeedOptions
{
    public const string SectionName = "Sergin:Connector:DevSeed";

    public const string SettingsName = "FID2 development";

    public int Count { get; set; }

    /// <summary>The first eight characters of every name: manufacturer flag (3), device type (3), function type (2).</summary>
    public string NamePrefix { get; set; } = string.Empty;

    public uint FirstSerial { get; set; } = 1;

    /// <summary>The client system title of the default settings record the seed creates when there is none.</summary>
    public string ClientSystemTitle { get; set; } = string.Empty;

    public string EncryptionKeyHex { get; set; } = string.Empty;

    public string AuthenticationKeyHex { get; set; } = string.Empty;

    public string MasterKeyHex { get; set; } = string.Empty;

    public ConnectorDevSeedGatewayOptions Gateways { get; set; } = new();

    public ConnectorDevSeedGoldcardOptions Goldcard { get; set; } = new();

    public ConnectorDevSeedLocalTimeOptions LocalTime { get; set; } = new();

    /// <summary>
    /// The names of the copied DeviceManagement models (<c>dc.device_model</c>) the seed opens FID2 model profiles for, with
    /// the three keys above as their defaults. Null, as unconfigured, is <see cref="DefaultModelNames"/>, the simulator's
    /// Iran Transfo models in <c>dev-seed.sql</c>; an empty list opens none. Null rather than the list itself because the
    /// configuration binder appends a configured list to a default one instead of replacing it.
    /// </summary>
    public IReadOnlyCollection<string>? ModelNames { get; set; }

    /// <summary><see cref="ModelNames"/> when unconfigured.</summary>
    public static IReadOnlyCollection<string> DefaultModelNames { get; } = ["ITF-1P-100", "ITF-3P-200", "ITF-DCU-50"];

    internal IReadOnlyCollection<string> ModelNamesOrDefault => ModelNames ?? DefaultModelNames;

    internal string NameOf(int index) => NameOf(FirstSerial + (uint)index);

    /// <summary>The name of the meter with this serial, one behind a gateway included.</summary>
    internal string NameOf(uint serial) => string.Create(CultureInfo.InvariantCulture, $"{NamePrefix}{serial:D8}");

    /// <summary>
    /// The DeviceManagement device id a seeded profile names: the first 16 bytes of SHA-256 over the name's UTF-8, read big
    /// endian. <c>docker-compose/.files/seed/dev-seed.sql</c> gives the simulator's devices the same id
    /// (<c>substr(encode(sha256(convert_to(name, 'UTF8')), 'hex'), 1, 32)::uuid</c>), so the profile and its device meet
    /// whichever of the two is seeded first.
    /// </summary>
    internal static Guid DeviceIdOf(string name)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(name), hash);
        return new Guid(hash[..16], bigEndian: true);
    }
}

/// <summary>
/// The gateways (DCUs) of the Development seed, as <c>Simulator:Gateways</c> plays them: named <see cref="NamePrefix"/> plus
/// serials from <see cref="FirstSerial"/>, each with <see cref="MetersPerGateway"/> meters behind it, whose names start with the
/// seed's own prefix. Off (<see cref="Count"/> 0) by default.
/// </summary>
public sealed class ConnectorDevSeedGatewayOptions
{
    public int Count { get; set; }

    /// <summary>The first eight characters of a gateway's name.</summary>
    public string NamePrefix { get; set; } = string.Empty;

    public uint FirstSerial { get; set; } = 1;

    public int MetersPerGateway { get; set; } = 5;

    /// <summary>The first gateway's meters have the first <see cref="MetersPerGateway"/> serials from here, and so on.</summary>
    public uint FirstMeterSerial { get; set; } = 10_001_001;

    internal string NameOf(int index)
        => string.Create(CultureInfo.InvariantCulture, $"{NamePrefix}{FirstSerial + (uint)index:D8}");

    internal IEnumerable<uint> MeterSerialsOf(int index)
        => Enumerable.Range(0, MetersPerGateway).Select(meter => FirstMeterSerial + (uint)(index * MetersPerGateway + meter));

    /// <summary>The address the simulated gateway knows a meter by: its serial, 4 bytes big endian.</summary>
    internal static byte[] AddressOf(uint serial)
    {
        byte[] address = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32BigEndian(address, serial);

        return address;
    }
}

/// <summary>
/// The seeded meters that take local time only, as <c>Simulator:DemandingShare</c> plays them: they get a connection profile of
/// their own with <see cref="TimeZone"/>. Off (<see cref="Count"/> 0) by default.
/// </summary>
public sealed class ConnectorDevSeedLocalTimeOptions
{
    public int Count { get; set; }

    /// <summary>The serial of the first of them, one of the seeded direct meters.</summary>
    public uint FirstSerial { get; set; } = 1;

    public string TimeZone { get; set; } = "Asia/Tehran";

    public string ConnectionProfileName { get; set; } = "FID2 local time";
}

/// <summary>
/// The Goldcard DCUs of the Development seed, as <c>Simulator:GoldcardGateways</c> plays them: named <c>GCED</c> plus numbers from
/// <see cref="FirstNumber"/>, each with <see cref="MetersPerGateway"/> meters behind it. Off (<see cref="Count"/> 0) by default.
/// The defaults equal the simulator's.
/// </summary>
public sealed class ConnectorDevSeedGoldcardOptions
{
    /// <summary>The connection profile the seed creates for the DCUs' model.</summary>
    public const string ConnectionProfileName = "Goldcard LLS";

    public int Count { get; set; }

    public uint FirstNumber { get; set; } = 90_000_005;

    public int MetersPerGateway { get; set; } = 3;

    /// <summary>The first DCU's meters have the first <see cref="MetersPerGateway"/> numbers from here, and so on.</summary>
    public long FirstMeterNumber { get; set; } = 175_800_006_421;

    /// <summary>The default password of the DCUs' model: the example of the vendor document, a test value only.</summary>
    public string Password { get; set; } = "12345678";

    /// <summary>The copied DeviceManagement model of the DCUs, as <c>dev-seed.sql</c> names it.</summary>
    public string DcuModelName { get; set; } = "GC-DCU-100";

    /// <summary>The copied DeviceManagement model of the meters behind them.</summary>
    public string MeterModelName { get; set; } = "GC-1P-100";

    internal string NameOf(int index) => string.Create(CultureInfo.InvariantCulture, $"GCED{FirstNumber + (uint)index:D8}");

    /// <summary>A meter's number is its name, and its ASCII bytes are its address behind the DCU.</summary>
    internal IEnumerable<string> MeterNumbersOf(int index)
        => Enumerable.Range(0, MetersPerGateway)
            .Select(meter => (FirstMeterNumber + (long)index * MetersPerGateway + meter).ToString(CultureInfo.InvariantCulture));
}

/// <summary>Names the offending key, as the listener's own options do.</summary>
internal sealed class ConnectorDevSeedOptionsValidator(DeviceStandardRegistry standards) : IValidateOptions<ConnectorDevSeedOptions>
{
    private const uint MaxSerial = 99_999_999;

    // The longest logical device name: 16 digits.
    private const long MaxMeterNumber = 9_999_999_999_999_999;

    public ValidateOptionsResult Validate(string? name, ConnectorDevSeedOptions options)
    {
        if (options.Count <= 0)
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();
        const string section = ConnectorDevSeedOptions.SectionName;
        IDeviceStandard? fid2 = LoadedOrFailure(failures, ConnectorDevSeedStandards.Fid2);
        if (options.Goldcard.Count > 0)
        {
            LoadedOrFailure(failures, ConnectorDevSeedStandards.GoldcardDcu);
        }

        if ((ulong)options.FirstSerial + (ulong)options.Count - 1 > MaxSerial)
        {
            failures.Add($"{section}:FirstSerial + Count - 1 must be at most {MaxSerial}.");
        }
        else if (options.NamePrefix is not { Length: 8 } || fid2?.ValidateName(options.NameOf(0)).IsError == true)
        {
            failures.Add($"{section}:NamePrefix must be eight characters that start an FID2 logical device name, e.g. SRG00107.");
        }

        AddGatewayFailures(failures, options.Gateways, fid2);
        AddGoldcardFailures(failures, options.Goldcard);
        AddLocalTimeFailures(failures, options);

        if (!new ClientSystemTitle(options.ClientSystemTitle ?? string.Empty).IsEightAscii)
        {
            failures.Add($"{section}:ClientSystemTitle must be eight ASCII characters.");
        }

        AddKeyFailure(failures, nameof(options.EncryptionKeyHex), options.EncryptionKeyHex);
        AddKeyFailure(failures, nameof(options.AuthenticationKeyHex), options.AuthenticationKeyHex);
        AddKeyFailure(failures, nameof(options.MasterKeyHex), options.MasterKeyHex);

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private IDeviceStandard? LoadedOrFailure(List<string> failures, DeviceStandardCode code)
    {
        if (standards.TryGet(code, out IDeviceStandard? standard))
        {
            return standard;
        }

        failures.Add($"{ConnectorDevSeedOptions.SectionName} needs the device standard '{code}', which is not loaded.");

        return null;
    }

    private static void AddGatewayFailures(List<string> failures, ConnectorDevSeedGatewayOptions gateways, IDeviceStandard? fid2)
    {
        if (gateways.Count <= 0)
        {
            return;
        }

        const string section = $"{ConnectorDevSeedOptions.SectionName}:Gateways";

        if (gateways.MetersPerGateway < 0)
        {
            failures.Add($"{section}:MetersPerGateway must not be negative.");
        }
        else if ((long)gateways.FirstMeterSerial + (long)gateways.Count * gateways.MetersPerGateway - 1 > MaxSerial)
        {
            failures.Add($"{section}:FirstMeterSerial plus all meters behind gateways must stay at or below {MaxSerial}.");
        }

        if ((long)gateways.FirstSerial + gateways.Count - 1 > MaxSerial)
        {
            failures.Add($"{section}:FirstSerial + Count - 1 must be at most {MaxSerial}.");
        }
        else if (gateways.NamePrefix is not { Length: 8 } || fid2?.ValidateName(gateways.NameOf(0)).IsError == true)
        {
            failures.Add($"{section}:NamePrefix must be eight characters that start an FID2 logical device name, e.g. SRG20007.");
        }
    }

    private static void AddGoldcardFailures(List<string> failures, ConnectorDevSeedGoldcardOptions goldcard)
    {
        if (goldcard.Count <= 0)
        {
            return;
        }

        const string section = $"{ConnectorDevSeedOptions.SectionName}:Goldcard";

        if ((long)goldcard.FirstNumber + goldcard.Count - 1 > MaxSerial)
        {
            failures.Add($"{section}:FirstNumber + Count - 1 must be at most {MaxSerial}.");
        }

        if (goldcard.MetersPerGateway < 0)
        {
            failures.Add($"{section}:MetersPerGateway must not be negative.");
        }
        else if (goldcard.FirstMeterNumber < 0
            || (long)goldcard.Count * goldcard.MetersPerGateway - 1 > MaxMeterNumber - goldcard.FirstMeterNumber)
        {
            failures.Add($"{section}:FirstMeterNumber must not be negative, and with all meters behind Goldcard DCUs must stay at or below {MaxMeterNumber}.");
        }

        if (!DevicePassword.IsValid(goldcard.Password))
        {
            failures.Add($"{section}:Password must be 1 to {DevicePassword.MaxLength} printable ASCII characters.");
        }

        if (string.IsNullOrWhiteSpace(goldcard.DcuModelName))
        {
            failures.Add($"{section}:DcuModelName is required.");
        }

        if (string.IsNullOrWhiteSpace(goldcard.MeterModelName))
        {
            failures.Add($"{section}:MeterModelName is required.");
        }
    }

    private static void AddLocalTimeFailures(List<string> failures, ConnectorDevSeedOptions options)
    {
        ConnectorDevSeedLocalTimeOptions localTime = options.LocalTime;
        if (localTime.Count <= 0)
        {
            return;
        }

        const string section = $"{ConnectorDevSeedOptions.SectionName}:LocalTime";

        if (localTime.FirstSerial < options.FirstSerial
            || (long)localTime.FirstSerial + localTime.Count > (long)options.FirstSerial + options.Count)
        {
            failures.Add($"{section}:FirstSerial and Count must stay within the seeded meters.");
        }

        if (ClockTimeZone.From(localTime.TimeZone) is not { IsKnown: true })
        {
            failures.Add($"{section}:TimeZone must be a time zone id such as Asia/Tehran.");
        }

        if (string.IsNullOrWhiteSpace(localTime.ConnectionProfileName))
        {
            failures.Add($"{section}:ConnectionProfileName is required.");
        }
    }

    private static void AddKeyFailure(List<string> failures, string key, string? value)
    {
        if (value is not { Length: DeviceKey.Length * 2 } || !value.All(char.IsAsciiHexDigit))
        {
            failures.Add($"{ConnectorDevSeedOptions.SectionName}:{key} must be {DeviceKey.Length * 2} hex characters.");
        }
    }
}
