using System.Text;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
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

    /// <summary>The DeviceManagement device model the device is of, read from its copy; null where no copy row exists.</summary>
    public DeviceModelReference? DeviceModelId { get; private set; }

    /// <summary>The connection profile the device names itself; null takes its model's, then the default record.</summary>
    public ConnectionProfileId? ConnectionProfileId { get; private set; }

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

    /// <summary>Stored, and set by the profile's own behaviour; <see cref="PendingReason"/> says why it is not Ready.</summary>
    public DeviceProfileStatus Status { get; private set; }

    public DeviceProfilePendingReason? PendingReason { get; private set; }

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

        profile.RefreshStatus();

        return profile;
    }

    /// <summary>Records the model of a profile that has none; a profile that has one keeps it.</summary>
    public void AttachToModel(DeviceModelReference modelId)
    {
        ArgumentNullException.ThrowIfNull(modelId);

        DeviceModelId ??= modelId;
    }

    /// <summary>Names the meter; its system title follows from the name.</summary>
    /// <exception cref="ArgumentException">The name is not an FID2 logical device name.</exception>
    public void Rename(LogicalDeviceName name)
    {
        ArgumentNullException.ThrowIfNull(name);

        SystemTitle = Fid2Standard.Derive(name);
        LogicalDeviceName = name;
        RefreshStatus();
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
        RefreshStatus();
    }

    // Today's rule: Ready once the name and all three own keys are there. The standard-aware rule replaces it later.
    private void RefreshStatus()
    {
        if (LogicalDeviceName is null)
        {
            Status = DeviceProfileStatus.Pending;
            PendingReason = DeviceProfilePendingReason.NoName;
        }
        else if (EncryptionKey is null || AuthenticationKey is null || MasterKey is null)
        {
            Status = DeviceProfileStatus.Pending;
            PendingReason = DeviceProfilePendingReason.KeyMissing;
        }
        else
        {
            Status = DeviceProfileStatus.Ready;
            PendingReason = null;
        }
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

/// <summary>A meter's logical device name: 1 to 16 characters. Which names are valid is the device standard's rule.</summary>
public sealed record LogicalDeviceName(string Value) : IValueObject<string>
{
    public const int MinLength = 1;
    public const int MaxLength = 16;
}

/// <summary>
/// A meter's system title, eight bytes: the key a ciphered push is looked up by. Whether it follows from the name or is
/// entered is the device standard's rule. Equal by value.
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
