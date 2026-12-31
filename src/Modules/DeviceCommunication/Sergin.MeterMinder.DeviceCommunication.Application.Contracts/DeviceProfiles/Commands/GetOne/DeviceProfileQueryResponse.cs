using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;

/// <summary>
/// One device profile as its pages show it. It carries whether each own key is set and where each effective key comes from,
/// never a key: the query reads <c>encryption_key IS NOT NULL</c> and never selects the key columns.
/// </summary>
/// <param name="DeviceIdText">The device's id as DeviceManagement shows it, from the copy of DM's names; DM's internal id
/// when the copy has no row for the device yet.</param>
/// <param name="ModelName">The device's model, from the copy; null while the copy has no row for it.</param>
/// <param name="ManufacturerName">The model's manufacturer, from the copy; null while the copy has no row for it.</param>
/// <param name="Standard">The model profile's device standard; Generic when the device has no live model profile.</param>
/// <param name="ConnectionProfileId">
/// The connection profile the device names itself; null when it inherits. Kept the device's own, not the effective one, because
/// the edit form fills its picker from it: an effective id there would be saved back as the device's own.
/// </param>
/// <param name="EffectiveConnectionProfileId">The connection profile the device is read with: its own, else its expected firmware's (its model's override), else its model's, else the default record.</param>
/// <param name="ConnectionProfileName">The effective connection profile's name.</param>
/// <param name="ConnectionProfileSource">Where the effective connection profile comes from.</param>
/// <param name="ConnectionProfileFirmwareVersion">The expected firmware's version text when <paramref name="ConnectionProfileSource"/> is
/// <see cref="ValueSource.FromFirmware"/> ("From firmware {version}"); null otherwise.</param>
/// <param name="ExpectedFirmwareId">The firmware DeviceManagement expects, from the copy of DM's facts; null when none is expected.</param>
/// <param name="ExpectedFirmwareVersion">The expected firmware's version text from its copy; null when none is expected, and
/// when it is expected but its copy is not (yet) there (<paramref name="ExpectedFirmwareCopied"/> is then false).</param>
/// <param name="ExpectedFirmwareCopied">False when a firmware is expected and the Connector has no live copy of it yet: the device
/// is then read as if none were expected. True when none is expected.</param>
/// <param name="ReportedFirmware">The firmware text the meter last answered; null until it answered. Display only: it never picks a connection profile.</param>
/// <param name="ReportedFirmwareAtUtc">When the meter's firmware was last read, changed or not; null until a read.</param>
/// <param name="Status">Pending or Ready (<c>DeviceProfileStatus</c>'s names).</param>
/// <param name="PendingReason">Why a Pending profile is not Ready; null when Ready.</param>
/// <param name="EncryptionKeySet">Whether the device holds its own encryption key.</param>
/// <param name="EncryptionKeySource">Where the effective encryption key comes from (own, the model's default, or nowhere).</param>
/// <param name="HighestPushCounter">Null until a push is accepted, and again after the effective key changes.</param>
/// <param name="ObjectListState">How the objects the meter listed compare with its expected firmware's list.</param>
public sealed record DeviceProfileQueryResponse(
    Guid Id,
    Guid DeviceId,
    string DeviceIdText,
    string? ModelName,
    string? ManufacturerName,
    DeviceStandardCode Standard,
    string? LogicalDeviceName,
    string? SystemTitleHex,
    Guid? ConnectionProfileId,
    Guid? EffectiveConnectionProfileId,
    string? ConnectionProfileName,
    ValueSource ConnectionProfileSource,
    string Status,
    DeviceProfilePendingReason? PendingReason,
    bool EncryptionKeySet,
    bool AuthenticationKeySet,
    bool MasterKeySet,
    ValueSource EncryptionKeySource,
    ValueSource AuthenticationKeySource,
    ValueSource MasterKeySource,
    long? HighestPushCounter,
    DateTime? LastReadAtUtc,
    string? ConnectionProfileFirmwareVersion,
    Guid? ExpectedFirmwareId,
    string? ExpectedFirmwareVersion,
    bool ExpectedFirmwareCopied,
    string? ReportedFirmware,
    DateTime? ReportedFirmwareAtUtc,
    ObjectListState ObjectListState)
{
    /// <summary>What the device is, from its model's copy (<see cref="DeviceKindNames"/>); a meter while the copy has no row for it.</summary>
    public string Kind { get; init; } = DeviceKindNames.Meter;

    /// <summary>DeviceManagement's id of the gateway the meter is under; null for a device that connects itself.</summary>
    public Guid? GatewayDeviceId { get; init; }

    /// <summary>
    /// The gateway's id as DeviceManagement shows it to the caller. Only the read by device asks for it; null also while
    /// <see cref="GatewayDeviceId"/> is set, when the gateway is deleted or out of the caller's reach.
    /// </summary>
    public string? GatewayDeviceIdText { get; init; }

    /// <summary>The meter's network on its gateway; null while the meter has no address there.</summary>
    public byte? GatewayNetworkId { get; init; }

    /// <summary>The meter's address on that network, in upper-case hex; null while it has none.</summary>
    public string? GatewayPhysicalAddress { get; init; }

    /// <summary>The effective connection profile's limit, which matters only for a gateway; null without a connection profile.</summary>
    public int? MaxParallelAssociations { get; init; }

    /// <summary>When the device's own connection started; null while it has none, and for a meter under a gateway.</summary>
    public DateTime? ConnectedSinceUtc { get; init; }

    /// <summary>
    /// Whether the meter's gateway is connected; null for a device under no gateway. Only the read by device tells it, and only when
    /// it names the gateway (<see cref="GatewayDeviceIdText"/>).
    /// </summary>
    public bool? GatewayConnected { get; init; }

    /// <summary>Where the effective password comes from (own, the model's default, or nowhere); never the password.</summary>
    public ValueSource PasswordSource { get; init; } = ValueSource.NotSet;

    /// <summary>Whether the meter's gateway signs in for it (its model follows <c>goldcard-dcu</c>), so the meter needs no keys here.</summary>
    public bool GatewaySignsIn { get; init; }
}
