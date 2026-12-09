using System.Globalization;
using System.Text;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.Connector.Domain.DeviceProfiles;

/// <summary>
/// What the Connector knows about one meter: the DeviceManagement device it belongs to, its FID2 logical device name and
/// the system title derived from it (the key a ciphered push is looked up by), the connection profile it uses, and its
/// three keys. Opened Pending when the device is created; Ready once it has a name and all three keys; retired (soft
/// deleted) when the device is deleted.
/// </summary>
public class DeviceProfile : AggregateRoot<DeviceProfileId>
{
    private DeviceProfile() { }

    public DeviceReference DeviceId { get; private set; }

    public LogicalDeviceName? LogicalDeviceName { get; private set; }

    /// <summary>Derived from <see cref="LogicalDeviceName"/>, and stored for the lookup index.</summary>
    public SystemTitle? SystemTitle { get; private set; }

    public ConnectionProfileId ConnectionProfileId { get; private set; }

    public DeviceKey? EncryptionKey { get; private set; }

    public DeviceKey? AuthenticationKey { get; private set; }

    public DeviceKey? MasterKey { get; private set; }

    /// <summary>
    /// The highest push invocation counter accepted; a push at or below it is a replay. Null until one is accepted (a new
    /// meter's first push carries 0), and again after the encryption or authentication key changes, since the meter's
    /// counter restarts with its keys.
    /// </summary>
    public uint? HighestPushCounter { get; private set; }

    public DateTime? LastReadAtUtc { get; private set; }

    public DeviceProfileStatus Status =>
        LogicalDeviceName is not null && EncryptionKey is not null && AuthenticationKey is not null && MasterKey is not null
            ? DeviceProfileStatus.Ready
            : DeviceProfileStatus.Pending;

    public static DeviceProfile Open(DeviceReference deviceId, ConnectionProfileId settingsId, LogicalDeviceName? name)
    {
        var profile = new DeviceProfile
        {
            Id = new DeviceProfileId(Guid.CreateVersion7()),
            DeviceId = deviceId,
            ConnectionProfileId = settingsId,
        };

        if (name is not null)
        {
            profile.Rename(name);
        }

        return profile;
    }

    /// <summary>Names the meter; its system title follows from the name.</summary>
    /// <exception cref="ArgumentException">The name is not an FID2 logical device name.</exception>
    public void Rename(LogicalDeviceName name)
    {
        ArgumentNullException.ThrowIfNull(name);

        SystemTitle = SystemTitle.From(name);
        LogicalDeviceName = name;
    }

    public void UseSettings(ConnectionProfileId settingsId) => ConnectionProfileId = settingsId;

    /// <summary>
    /// Replaces the keys given; a null keeps the stored key. A new encryption or authentication key (one that differs from the
    /// stored key) forgets the highest push counter: the meter's invocation counter restarts with its keys.
    /// </summary>
    public void SetKeys(DeviceKey? encryption, DeviceKey? authentication, DeviceKey? master)
    {
        bool encryptionChanges = encryption is not null && encryption != EncryptionKey;
        bool authenticationChanges = authentication is not null && authentication != AuthenticationKey;
        if (encryptionChanges || authenticationChanges)
        {
            HighestPushCounter = null;
        }

        EncryptionKey = encryption ?? EncryptionKey;
        AuthenticationKey = authentication ?? AuthenticationKey;
        MasterKey = master ?? MasterKey;
    }

    /// <summary>The listener read the meter: records when, and raises <see cref="DeviceReadDomainEvent"/> with what it read.</summary>
    /// <exception cref="InvalidOperationException">The profile has no name, so no meter could have been read under it.</exception>
    public void RecordRead(DeviceReadValues values, DateTime readAtUtc)
    {
        ArgumentNullException.ThrowIfNull(values);

        LogicalDeviceName name = LogicalDeviceName
            ?? throw new InvalidOperationException("A device profile with no logical device name cannot record a read.");

        LastReadAtUtc = readAtUtc;
        Raise(new DeviceReadDomainEvent(Guid.CreateVersion7(), readAtUtc, Id, DeviceId, name, values));
    }
}

/// <summary>What one read of a meter returned: its clock, its serial number (device ID 1) and active energy import.</summary>
public sealed record DeviceReadValues(DateTimeOffset MeterClock, string SerialNumber, long ActiveEnergyImportWh) : IValueObject;

/// <summary>A meter was read; translated to <c>cn.device.read.v1</c> in the save that records it.</summary>
public sealed record DeviceReadDomainEvent(
    Guid Id,
    DateTime OccurredOnUtc,
    DeviceProfileId ProfileId,
    DeviceReference DeviceId,
    LogicalDeviceName LogicalDeviceName,
    DeviceReadValues Values) : IDomainEvent;

/// <summary>Pending (a name or a key missing) or Ready. A retired profile is a soft-deleted one, never loaded.</summary>
public enum DeviceProfileStatus
{
    Pending,
    Ready,
}

public sealed record DeviceProfileId(Guid Value) : IValueObject<Guid>;

/// <summary>DeviceManagement's internal device id. The Connector never reads <c>dm</c>; the id arrives on its events.</summary>
public sealed record DeviceReference(Guid Value) : IValueObject<Guid>;

/// <summary>
/// An FID2 logical device name (§4.2): three upper-case letters (the manufacturer flag), the device type (three digits,
/// up to 255), the function type (two digits, up to 15) and the serial number (eight digits).
/// </summary>
public sealed record LogicalDeviceName(string Value) : IValueObject<string>
{
    public const int Length = 16;

    public static bool IsValid(string? value)
    {
        if (value is not { Length: Length }
            || value.AsSpan(0, 3).ContainsAnyExceptInRange('A', 'Z')
            || value.AsSpan(3).ContainsAnyExceptInRange('0', '9'))
        {
            return false;
        }

        return int.Parse(value.AsSpan(3, 3), NumberStyles.None, CultureInfo.InvariantCulture) <= byte.MaxValue
            && int.Parse(value.AsSpan(6, 2), NumberStyles.None, CultureInfo.InvariantCulture) <= 0x0F;
    }
}

/// <summary>
/// An FID2 system title (§4.1), eight bytes saying what the logical device name says: the manufacturer flag in ASCII, the
/// device type, the function type in the high nibble of byte 4 with serial bits 24-27 in its low nibble, and the low 24 bits
/// of the serial. Equal by value.
/// </summary>
public sealed record SystemTitle : IValueObject<byte[]>
{
    public const int Length = 8;

    public SystemTitle(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value.Length != Length)
        {
            throw new ArgumentException($"A system title is {Length} bytes.", nameof(value));
        }

        Value = [.. value];
    }

    public byte[] Value { get; }

    /// <exception cref="ArgumentException">The name is not an FID2 logical device name.</exception>
    public static SystemTitle From(LogicalDeviceName name)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (!LogicalDeviceName.IsValid(name.Value))
        {
            throw new ArgumentException("The name is not an FID2 logical device name.", nameof(name));
        }

        string text = name.Value;
        byte deviceType = byte.Parse(text.AsSpan(3, 3), NumberStyles.None, CultureInfo.InvariantCulture);
        byte functionType = byte.Parse(text.AsSpan(6, 2), NumberStyles.None, CultureInfo.InvariantCulture);
        uint serial = uint.Parse(text.AsSpan(8, 8), NumberStyles.None, CultureInfo.InvariantCulture);

        byte[] title = new byte[Length];
        Encoding.ASCII.GetBytes(text.AsSpan(0, 3), title);
        title[3] = deviceType;
        title[4] = (byte)(((uint)functionType << 4) | ((serial >> 24) & 0x0F));
        title[5] = (byte)(serial >> 16);
        title[6] = (byte)(serial >> 8);
        title[7] = (byte)serial;

        return new SystemTitle(title);
    }

    public bool Equals(SystemTitle? other) => other is not null && Value.AsSpan().SequenceEqual(other.Value);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.AddBytes(Value);
        return hash.ToHashCode();
    }
}

/// <summary>
/// A 16-byte AES-128 meter key. Equal by value. It never prints: <see cref="ToString"/> names the type only, so a key
/// cannot reach a log, an exception message or a response through string formatting.
/// </summary>
public sealed record DeviceKey : IValueObject<byte[]>
{
    public const int Length = 16;

    public DeviceKey(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value.Length != Length)
        {
            throw new ArgumentException($"A device key is {Length} bytes.", nameof(value));
        }

        Value = [.. value];
    }

    public byte[] Value { get; }

    public bool Equals(DeviceKey? other) => other is not null && Value.AsSpan().SequenceEqual(other.Value);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.AddBytes(Value);
        return hash.ToHashCode();
    }

    public override string ToString()
    {
        var builder = new StringBuilder("DeviceKey { ");
        PrintMembers(builder);
        return builder.Append(" }").ToString();
    }

    // The record's own printer, replaced too so nothing that reaches the members can print the bytes. Its shape is the
    // compiler's (an instance method returning bool), which is why the two Sonar rules below do not apply.
#pragma warning disable S2325, S3241
    private bool PrintMembers(StringBuilder builder)
#pragma warning restore S2325, S3241
    {
        builder.Append("Value = [hidden]");
        return true;
    }
}
