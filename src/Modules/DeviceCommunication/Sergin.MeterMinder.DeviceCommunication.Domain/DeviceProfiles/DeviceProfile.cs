using System.Text;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

/// <summary>
/// What the Connector knows about one meter: the DeviceManagement device it belongs to and its model, its logical device
/// name and its system title (the key a ciphered push is looked up by), and the connection profile, three keys and password it
/// holds of its own; each of those left null is inherited from its model's profile. Opened Pending when the device is created;
/// retired (soft deleted) when the device is deleted. <see cref="Status"/> and <see cref="PendingReason"/> are stored and
/// set by <see cref="DeviceProfileReadiness"/> alone, re-run in every save that changes the profile (every change raises
/// <see cref="DeviceProfileChanged"/>).
/// </summary>
public class DeviceProfile : AggregateRoot<DeviceProfileId>
{
    private DeviceProfile() { }

    /// <summary>The most characters of a reported firmware kept; longer than any version text DeviceManagement stores (100).</summary>
    public const int ReportedFirmwareMaxLength = 200;

    public DeviceReference DeviceId { get; private set; }

    public LogicalDeviceName? LogicalDeviceName { get; private set; }

    /// <summary>The lookup key, stored for the index: derived from the name under a deriving standard, else entered.</summary>
    public SystemTitle? SystemTitle { get; private set; }

    /// <summary>The DeviceManagement device model the device is of; its profile is where inherited values come from.</summary>
    public DeviceModelReference? DeviceModelId { get; private set; }

    /// <summary>
    /// The firmware version DeviceManagement says the device should run, from its copy; null when none is expected. It names a
    /// copy (<see cref="FirmwareVersion"/>) that may not have arrived yet, which the connection rule treats as no firmware.
    /// What the meter reports never reaches this aggregate.
    /// </summary>
    public FirmwareVersionReference? ExpectedFirmwareId { get; private set; }

    /// <summary>The source time of the event or sync that last wrote <see cref="ExpectedFirmwareId"/>; null until one did.</summary>
    public DateTime? ExpectedFirmwareSourceAtUtc { get; private set; }

    /// <summary>
    /// The gateway DeviceManagement says the meter is registered under, from its copy; null for one that connects itself. The
    /// gateway may have no profile here, or be deleted there.
    /// </summary>
    public DeviceReference? GatewayDeviceId { get; private set; }

    /// <summary>The source time of the event or sync that last wrote <see cref="GatewayDeviceId"/>; null until one did.</summary>
    public DateTime? GatewaySourceAtUtc { get; private set; }

    /// <summary>The meter's network at its gateway. Set and cleared with <see cref="GatewayPhysicalAddress"/>.</summary>
    public GatewayNetworkId? GatewayNetworkId { get; private set; }

    /// <summary>The meter's address on that network; null until entered, which keeps a meter under a gateway Pending.</summary>
    public GatewayPhysicalAddress? GatewayPhysicalAddress { get; private set; }

    /// <summary>The connection profile the device names itself; null takes its model's, then the default record.</summary>
    public ConnectionProfileId? ConnectionProfileId { get; private set; }

    /// <summary>The device's own key; null inherits its model's default.</summary>
    public DeviceKey? EncryptionKey { get; private set; }

    /// <summary>The device's own key; null inherits its model's default.</summary>
    public DeviceKey? AuthenticationKey { get; private set; }

    /// <summary>The device's own key; null inherits its model's default.</summary>
    public DeviceKey? MasterKey { get; private set; }

    /// <summary>The device's own password, for a standard that signs in with one; null inherits its model's default.</summary>
    public DevicePassword? Password { get; private set; }

    /// <summary>
    /// The highest push invocation counter accepted; a push at or below it is a replay. Null until one is accepted (a new
    /// meter's first push carries 0), and again whenever the effective encryption or authentication key changes, since the
    /// meter's counter restarts with its keys.
    /// </summary>
    public uint? HighestPushCounter { get; private set; }

    public DateTime? LastReadAtUtc { get; private set; }

    /// <summary>
    /// The firmware text the meter last answered, normalized (<see cref="ReportFirmware"/>); null until one answered. It is
    /// only what the meter said: it never picks the connection profile (the expected firmware does).
    /// </summary>
    public string? ReportedFirmware { get; private set; }

    /// <summary>When <see cref="ReportedFirmware"/> was last read, changed or not; null until a read.</summary>
    public DateTime? ReportedFirmwareAtUtc { get; private set; }

    /// <summary>Stored; set only by <see cref="ApplyReadiness"/>. <see cref="PendingReason"/> says why it is not Ready.</summary>
    public DeviceProfileStatus Status { get; private set; }

    public DeviceProfilePendingReason? PendingReason { get; private set; }

    /// <summary>Opens a profile Pending with no name; the readiness run in its save then judges it.</summary>
    public static DeviceProfile Open(
        DeviceReference deviceId,
        DeviceModelReference? deviceModelId,
        LogicalDeviceName? name,
        FirmwareVersionReference? expectedFirmwareId = null,
        DateTime? expectedFirmwareAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(deviceId);

        var profile = new DeviceProfile
        {
            Id = new DeviceProfileId(Guid.CreateVersion7()),
            DeviceId = deviceId,
            DeviceModelId = deviceModelId,
            LogicalDeviceName = name,
            ExpectedFirmwareId = expectedFirmwareId,
            ExpectedFirmwareSourceAtUtc = expectedFirmwareAtUtc is { } at ? SourceTime.Of(at) : null,
            Status = DeviceProfileStatus.Pending,
            PendingReason = DeviceProfilePendingReason.NoName,
        };

        profile.RaiseChanged();

        return profile;
    }

    /// <summary>Records the model of a profile that has none; a profile that has one keeps it, and nothing is raised.</summary>
    public void AttachToModel(DeviceModelReference modelId)
    {
        ArgumentNullException.ThrowIfNull(modelId);

        if (DeviceModelId is not null)
        {
            return;
        }

        DeviceModelId = modelId;
        RaiseChanged();
    }

    /// <summary>
    /// Takes the firmware DeviceManagement expects (null: none) when the event is strictly newer than what was last written,
    /// so unordered deliveries leave the newest. Returns whether it did. Raises nothing: the expected firmware moves neither
    /// readiness nor the keys.
    /// </summary>
    public bool ApplyExpectedFirmware(FirmwareVersionReference? firmwareId, DateTime occurredOnUtc)
    {
        DateTime at = SourceTime.Of(occurredOnUtc);

        if (ExpectedFirmwareSourceAtUtc is { } last && at <= last)
        {
            return false;
        }

        ExpectedFirmwareId = firmwareId;
        ExpectedFirmwareSourceAtUtc = at;

        return true;
    }

    /// <summary>
    /// Takes the gateway DeviceManagement says the meter is under (null: none) when the event is strictly newer than what was
    /// last written, so unordered deliveries leave the newest. Returns whether it did. A changed gateway clears the address,
    /// which could reach another meter behind the new one.
    /// </summary>
    public bool ApplyGateway(DeviceReference? gatewayDeviceId, DateTime occurredOnUtc)
    {
        DateTime at = SourceTime.Of(occurredOnUtc);

        if (GatewaySourceAtUtc is { } last && at <= last)
        {
            return false;
        }

        GatewaySourceAtUtc = at;

        if (gatewayDeviceId != GatewayDeviceId)
        {
            GatewayDeviceId = gatewayDeviceId;
            GatewayNetworkId = null;
            GatewayPhysicalAddress = null;
            RaiseChanged();
        }

        return true;
    }

    /// <summary>Records how the meter's gateway addresses it.</summary>
    /// <exception cref="InvalidOperationException">The device is under no gateway, so it has no address there.</exception>
    public void SetGatewayAddress(GatewayNetworkId networkId, GatewayPhysicalAddress address)
    {
        ArgumentNullException.ThrowIfNull(networkId);
        ArgumentNullException.ThrowIfNull(address);

        if (GatewayDeviceId is null)
        {
            throw new InvalidOperationException("A device under no gateway has no address there.");
        }

        GatewayNetworkId = networkId;
        GatewayPhysicalAddress = address;
        RaiseChanged();
    }

    /// <summary>Names the meter. Whether the name is valid, and the title under a deriving standard, are readiness's.</summary>
    public void Rename(LogicalDeviceName name)
    {
        ArgumentNullException.ThrowIfNull(name);

        LogicalDeviceName = name;
        RaiseChanged();
    }

    /// <summary>
    /// Names a profile that has no name with the one its standard reads from the device id; a named profile keeps its name.
    /// Raises nothing: it is called while a save reconsiders the model's devices, which judges them next.
    /// </summary>
    public void PrefillName(LogicalDeviceName name)
    {
        ArgumentNullException.ThrowIfNull(name);

        LogicalDeviceName ??= name;
    }

    /// <summary>Enters the system title; under a deriving standard readiness replaces it with the derived one.</summary>
    public void EnterSystemTitle(SystemTitle? title)
    {
        SystemTitle = title;
        RaiseChanged();
    }

    /// <summary>Names the connection profile the device uses; null inherits its model's, then the default record.</summary>
    public void UseConnectionProfile(ConnectionProfileId? id)
    {
        ConnectionProfileId = id;
        RaiseChanged();
    }

    /// <summary>
    /// Sets the own keys given; a null keeps the stored one. An encryption or authentication key that differs from the
    /// <em>effective</em> one (own, else <paramref name="model"/>'s) forgets the highest push counter.
    /// </summary>
    public void SetKeys(DeviceKey? encryption, DeviceKey? authentication, DeviceKey? master, DeviceModelProfile? model)
    {
        bool encryptionChanges = encryption is not null && encryption != EffectiveKey(DeviceKeyKind.Encryption, model);
        bool authenticationChanges = authentication is not null && authentication != EffectiveKey(DeviceKeyKind.Authentication, model);
        if (encryptionChanges || authenticationChanges)
        {
            HighestPushCounter = null;
        }

        EncryptionKey = encryption ?? EncryptionKey;
        AuthenticationKey = authentication ?? AuthenticationKey;
        MasterKey = master ?? MasterKey;
        RaiseChanged();
    }

    /// <summary>
    /// Drops one own key, so the device inherits <paramref name="model"/>'s again; a key not held changes nothing. Clearing
    /// an encryption or authentication key that differs from the model's default forgets the highest push counter.
    /// </summary>
    public void ClearKey(DeviceKeyKind kind, DeviceModelProfile? model)
    {
        DeviceKey? own = OwnKey(kind);
        if (own is null)
        {
            return;
        }

        if (kind is DeviceKeyKind.Encryption or DeviceKeyKind.Authentication && own != model?.DefaultKey(kind))
        {
            HighestPushCounter = null;
        }

        switch (kind)
        {
            case DeviceKeyKind.Encryption:
                EncryptionKey = null;
                break;
            case DeviceKeyKind.Authentication:
                AuthenticationKey = null;
                break;
            case DeviceKeyKind.Master:
                MasterKey = null;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
        }

        RaiseChanged();
    }

    /// <summary>Sets the own password.</summary>
    public void SetPassword(DevicePassword password)
    {
        ArgumentNullException.ThrowIfNull(password);

        Password = password;
        RaiseChanged();
    }

    /// <summary>Drops the own password, so the device inherits its model's again; one not held changes nothing.</summary>
    public void ClearPassword()
    {
        if (Password is null)
        {
            return;
        }

        Password = null;
        RaiseChanged();
    }

    /// <summary>
    /// Re-points the profile at another model (the device moved in DeviceManagement). An encryption or authentication key
    /// the device inherits whose default differs between <paramref name="from"/> and <paramref name="to"/> forgets the
    /// highest push counter. Moving to the model it is on changes nothing.
    /// </summary>
    public void MoveToModel(DeviceModelReference deviceModelId, DeviceModelProfile? from, DeviceModelProfile? to)
    {
        ArgumentNullException.ThrowIfNull(deviceModelId);

        if (deviceModelId == DeviceModelId)
        {
            return;
        }

        ForgetPushCounterIfInheriting(
            from?.DefaultKey(DeviceKeyKind.Encryption) != to?.DefaultKey(DeviceKeyKind.Encryption),
            from?.DefaultKey(DeviceKeyKind.Authentication) != to?.DefaultKey(DeviceKeyKind.Authentication));

        DeviceModelId = deviceModelId;
        RaiseChanged();
    }

    /// <summary>
    /// Forgets the highest push counter when an inherited encryption or authentication key changed (its model's default did).
    /// Raises nothing: it is called while a save is reconsidering the model's devices.
    /// </summary>
    public void ForgetPushCounterIfInheriting(bool encryptionChanged, bool authenticationChanged)
    {
        if (encryptionChanged && EncryptionKey is null || authenticationChanged && AuthenticationKey is null)
        {
            HighestPushCounter = null;
        }
    }

    /// <summary>The key the device uses: its own, else <paramref name="model"/>'s default.</summary>
    public DeviceKey? EffectiveKey(DeviceKeyKind kind, DeviceModelProfile? model) => OwnKey(kind) ?? model?.DefaultKey(kind);

    /// <summary>The password the device uses: its own, else <paramref name="model"/>'s default.</summary>
    public DevicePassword? EffectivePassword(DeviceModelProfile? model) => Password ?? model?.Password;

    /// <summary>
    /// The connection profile the device is read with, and where it comes from: its own; else the one its model names for its
    /// expected firmware, when that firmware's copy is live (a copy not arrived yet, or removed, counts as no expected
    /// firmware); else the model's; else the default record (a null id, left to the caller). The listener, the Cosem limits
    /// and the SQL of the lists and panels (<c>DeviceProfileQueryRepository</c>) all follow this order; what the meter
    /// reports never enters it.
    /// </summary>
    public EffectiveConnection ResolveConnection(DeviceModelProfile? model, FirmwareVersion? expectedFirmware)
    {
        if (ConnectionProfileId is { } own)
        {
            return new EffectiveConnection(own, ConnectionProfileSource.Own);
        }

        if (ExpectedFirmwareId is { } expectedId
            && expectedFirmware is { RemovedAtUtc: null } live
            && live.FirmwareVersionId == expectedId
            && model?.ConnectionFor(expectedId) is { } firmwareConnection)
        {
            return new EffectiveConnection(firmwareConnection, ConnectionProfileSource.Firmware);
        }

        return model?.ConnectionProfileId is { } modelConnection
            ? new EffectiveConnection(modelConnection, ConnectionProfileSource.Model)
            : new EffectiveConnection(null, ConnectionProfileSource.Default);
    }

    /// <summary>The id <see cref="ResolveConnection"/> names; null leaves the default record to the caller.</summary>
    public ConnectionProfileId? EffectiveConnectionProfileId(DeviceModelProfile? model, FirmwareVersion? expectedFirmware)
        => ResolveConnection(model, expectedFirmware).Id;

    /// <summary>
    /// Stores what <see cref="DeviceProfileReadiness"/> found, and under a deriving standard the title with it. Raises
    /// nothing, so the readiness run a change starts cannot start another.
    /// </summary>
    public void ApplyReadiness(DeviceProfileReadinessResult result, bool standardDerivesTitle)
    {
        ArgumentNullException.ThrowIfNull(result);

        Status = result.Status;
        PendingReason = result.Reason;

        if (standardDerivesTitle)
        {
            SystemTitle = result.SystemTitle;
        }
    }

    /// <summary>
    /// Lets go of the system title before the profile is retired (removed, a soft delete), so a profile waiting for the
    /// title can take it in the same save: the title's unique index covers live rows only, and a save writes the retirement
    /// before the taking only when the retired row's title changes too. Raises nothing.
    /// </summary>
    public void ReleaseSystemTitle() => SystemTitle = null;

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

    /// <summary>
    /// The meter answered its firmware: <paramref name="raw"/> is trimmed of spaces and NULs (meters pad the text) and cut at <see cref="ReportedFirmwareMaxLength"/>, and
    /// <see cref="ReportedFirmwareAtUtc"/> moves to <paramref name="readAtUtc"/> on every read. Raises
    /// <see cref="DeviceFirmwareReportedDomainEvent"/> only when the text is new or differs from the stored one, so a meter that
    /// connects every few minutes does not fill the outbox. Returns whether it raised. A text with nothing in it is no answer:
    /// nothing changes and false is returned.
    /// </summary>
    public bool ReportFirmware(string raw, DateTime readAtUtc)
    {
        ArgumentNullException.ThrowIfNull(raw);

        string firmware = TrimFirmware(raw);
        if (firmware.Length > ReportedFirmwareMaxLength)
        {
            firmware = TrimFirmware(firmware[..ReportedFirmwareMaxLength]);
        }

        if (firmware.Length == 0)
        {
            return false;
        }

        ReportedFirmwareAtUtc = readAtUtc;
        if (firmware == ReportedFirmware)
        {
            return false;
        }

        ReportedFirmware = firmware;
        Raise(new DeviceFirmwareReportedDomainEvent(Guid.CreateVersion7(), readAtUtc, Id, DeviceId, firmware, readAtUtc));

        return true;
    }

    /// <summary>
    /// <paramref name="text"/> without the white space and the NULs a meter pads its firmware with, at both ends. A version text
    /// is compared with a reported one only after this.
    /// </summary>
    public static string TrimFirmware(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        int start = 0;
        int end = text.Length;

        while (start < end && IsPadding(text[start]))
        {
            start++;
        }

        while (end > start && IsPadding(text[end - 1]))
        {
            end--;
        }

        return text[start..end];
    }

    private static bool IsPadding(char c) => c == '\0' || char.IsWhiteSpace(c);

    private DeviceKey? OwnKey(DeviceKeyKind kind) => kind switch
    {
        DeviceKeyKind.Encryption => EncryptionKey,
        DeviceKeyKind.Authentication => AuthenticationKey,
        DeviceKeyKind.Master => MasterKey,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private void RaiseChanged() => Raise(new DeviceProfileChanged(Guid.CreateVersion7(), DateTime.UtcNow, Id));
}

/// <summary>Where a device's effective connection profile comes from; <see cref="Default"/> is the record marked default.</summary>
public enum ConnectionProfileSource
{
    Own,
    Firmware,
    Model,
    Default,
}

/// <summary>The connection profile a device is read with (null for <see cref="ConnectionProfileSource.Default"/>) and its source.</summary>
public sealed record EffectiveConnection(ConnectionProfileId? Id, ConnectionProfileSource Source) : IValueObject;

/// <summary>A device profile changed; its handler re-runs readiness in the same save.</summary>
public sealed record DeviceProfileChanged(Guid Id, DateTime OccurredOnUtc, DeviceProfileId ProfileId) : IDomainEvent;

/// <summary>
/// What one read of a device returned: its clock, its serial number (device ID 1) and active energy import, which is null for
/// a gateway: it measures none.
/// </summary>
public sealed record DeviceReadValues(DateTimeOffset MeterClock, string SerialNumber, long? ActiveEnergyImportWh) : IValueObject;

/// <summary>A meter was read; translated to <c>dc.device.read.v1</c> in the save that records it.</summary>
public sealed record DeviceReadDomainEvent(
    Guid Id,
    DateTime OccurredOnUtc,
    DeviceProfileId ProfileId,
    DeviceReference DeviceId,
    LogicalDeviceName LogicalDeviceName,
    DeviceReadValues Values) : IDomainEvent;

/// <summary>A meter reported a firmware text other than the stored one (or its first); translated to <c>dc.device.firmware-reported.v1</c>.</summary>
public sealed record DeviceFirmwareReportedDomainEvent(
    Guid Id,
    DateTime OccurredOnUtc,
    DeviceProfileId ProfileId,
    DeviceReference DeviceId,
    string Firmware,
    DateTime ReadAtUtc) : IDomainEvent;

/// <summary>Pending (see <see cref="DeviceProfilePendingReason"/>) or Ready. A retired profile is a soft-deleted one, never loaded.</summary>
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
