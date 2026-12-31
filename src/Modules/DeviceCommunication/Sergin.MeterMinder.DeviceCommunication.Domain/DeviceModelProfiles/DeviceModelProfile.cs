using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;

/// <summary>
/// What the Connector holds for a DeviceManagement device model: the device standard its devices follow, the connection
/// profile they take unless they name another, and the default keys and password they inherit while they hold none of their own. One live
/// record per model (<c>ix_device_model_profile_device_model_id</c>). A model with no record is Generic with no defaults.
/// </summary>
public class DeviceModelProfile : AggregateRoot<DeviceModelProfileId>
{
    private readonly List<FirmwareConnection> firmwareConnections = [];

    private DeviceModelProfile() { }

    public DeviceModelReference DeviceModelId { get; private set; } = null!;

    public DeviceStandardCode Standard { get; private set; } = DeviceStandardCode.Generic;

    public ConnectionProfileId? ConnectionProfileId { get; private set; }

    public DeviceKey? EncryptionKey { get; private set; }

    public DeviceKey? AuthenticationKey { get; private set; }

    public DeviceKey? MasterKey { get; private set; }

    /// <summary>The default password, for a standard that signs in with one.</summary>
    public DevicePassword? Password { get; private set; }

    /// <summary>The connection profile a firmware version of the model has of its own, at most one per version.</summary>
    public IReadOnlyCollection<FirmwareConnection> FirmwareConnections => firmwareConnections;

    /// <param name="deviceModelId">The DeviceManagement model.</param>
    /// <param name="standard">Generic when null.</param>
    public static DeviceModelProfile Open(DeviceModelReference deviceModelId, DeviceStandardCode? standard = null)
    {
        ArgumentNullException.ThrowIfNull(deviceModelId);

        return new DeviceModelProfile
        {
            Id = new DeviceModelProfileId(Guid.CreateVersion7()),
            DeviceModelId = deviceModelId,
            Standard = standard ?? DeviceStandardCode.Generic,
        };
    }

    /// <summary>Chooses the standard and the connection profile (null: devices take the default record); raises only on a change.</summary>
    public void Update(DeviceStandardCode standard, ConnectionProfileId? connectionProfileId)
    {
        ArgumentNullException.ThrowIfNull(standard);

        if (Standard == standard && ConnectionProfileId == connectionProfileId)
        {
            return;
        }

        Standard = standard;
        ConnectionProfileId = connectionProfileId;
        RaiseChanged(encryptionChanged: false, authenticationChanged: false);
    }

    /// <summary>The connection profile the model names for a firmware version, if it names one.</summary>
    public ConnectionProfileId? ConnectionFor(FirmwareVersionReference firmware)
        => firmwareConnections.Find(c => c.FirmwareVersionId == firmware)?.ConnectionProfileId;

    /// <summary>Names the connection profile devices expecting the firmware version use; raises only on a change.</summary>
    public void SetFirmwareConnection(FirmwareVersionReference firmware, ConnectionProfileId connectionProfileId)
    {
        ArgumentNullException.ThrowIfNull(firmware);
        ArgumentNullException.ThrowIfNull(connectionProfileId);

        FirmwareConnection? existing = firmwareConnections.Find(c => c.FirmwareVersionId == firmware);

        if (existing is null)
        {
            firmwareConnections.Add(FirmwareConnection.Of(firmware, connectionProfileId));
        }
        else if (existing.ConnectionProfileId == connectionProfileId)
        {
            return;
        }
        else
        {
            existing.Use(connectionProfileId);
        }

        RaiseChanged(encryptionChanged: false, authenticationChanged: false);
    }

    /// <summary>Drops a firmware version's own connection profile (also when the version is removed); one not held raises nothing.</summary>
    public void ClearFirmwareConnection(FirmwareVersionReference firmware)
    {
        ArgumentNullException.ThrowIfNull(firmware);

        if (firmwareConnections.RemoveAll(c => c.FirmwareVersionId == firmware) > 0)
        {
            RaiseChanged(encryptionChanged: false, authenticationChanged: false);
        }
    }

    /// <summary>Replaces the default keys given; a null keeps the stored key. Raises only when one differs from what was stored.</summary>
    public void SetDefaultKeys(DeviceKey? encryption, DeviceKey? authentication, DeviceKey? master)
    {
        bool encryptionChanged = encryption is not null && encryption != EncryptionKey;
        bool authenticationChanged = authentication is not null && authentication != AuthenticationKey;
        bool masterChanged = master is not null && master != MasterKey;

        if (!encryptionChanged && !authenticationChanged && !masterChanged)
        {
            return;
        }

        EncryptionKey = encryption ?? EncryptionKey;
        AuthenticationKey = authentication ?? AuthenticationKey;
        MasterKey = master ?? MasterKey;
        RaiseChanged(encryptionChanged, authenticationChanged);
    }

    /// <summary>Drops one default key; a key already absent raises nothing.</summary>
    public void ClearDefaultKey(DeviceKeyKind kind)
    {
        if (DefaultKey(kind) is null)
        {
            return;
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

        RaiseChanged(kind == DeviceKeyKind.Encryption, kind == DeviceKeyKind.Authentication);
    }

    /// <summary>Replaces the default password; raises only when it differs from what was stored.</summary>
    public void SetDefaultPassword(DevicePassword password)
    {
        ArgumentNullException.ThrowIfNull(password);

        if (password == Password)
        {
            return;
        }

        Password = password;
        RaiseChanged(encryptionChanged: false, authenticationChanged: false);
    }

    /// <summary>Drops the default password; one already absent raises nothing.</summary>
    public void ClearDefaultPassword()
    {
        if (Password is null)
        {
            return;
        }

        Password = null;
        RaiseChanged(encryptionChanged: false, authenticationChanged: false);
    }

    public DeviceKey? DefaultKey(DeviceKeyKind kind) => kind switch
    {
        DeviceKeyKind.Encryption => EncryptionKey,
        DeviceKeyKind.Authentication => AuthenticationKey,
        DeviceKeyKind.Master => MasterKey,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private void RaiseChanged(bool encryptionChanged, bool authenticationChanged)
        => Raise(new DeviceModelProfileChanged(Guid.CreateVersion7(), DateTime.UtcNow, Id, DeviceModelId, encryptionChanged, authenticationChanged));
}

/// <summary>
/// A model profile's standard, connection profile, default keys or default password changed. <c>*Changed</c> means the stored default key now
/// differs from before; the devices that inherit it are reconsidered by a later handler.
/// </summary>
public sealed record DeviceModelProfileChanged(
    Guid Id,
    DateTime OccurredOnUtc,
    DeviceModelProfileId ProfileId,
    DeviceModelReference DeviceModelId,
    bool EncryptionChanged,
    bool AuthenticationChanged) : IDomainEvent;

public sealed record DeviceModelProfileId(Guid Value) : IValueObject<Guid>;

/// <summary>A firmware version of the model and the connection profile its devices use. A child of the model profile.</summary>
public sealed class FirmwareConnection
{
    private FirmwareConnection() { }

    public FirmwareVersionReference FirmwareVersionId { get; private set; } = null!;

    public ConnectionProfileId ConnectionProfileId { get; private set; } = null!;

    internal static FirmwareConnection Of(FirmwareVersionReference firmware, ConnectionProfileId connectionProfileId)
        => new() { FirmwareVersionId = firmware, ConnectionProfileId = connectionProfileId };

    internal void Use(ConnectionProfileId connectionProfileId) => ConnectionProfileId = connectionProfileId;
}
