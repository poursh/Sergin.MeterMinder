using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;

/// <summary>
/// What the Connector holds for a DeviceManagement device model: the device standard its devices follow, the connection
/// profile they take unless they name another, and default keys they inherit while they hold none of their own. One live
/// record per model (<c>ix_device_model_profile_device_model_id</c>). A model with no record is Generic with no defaults.
/// </summary>
public class DeviceModelProfile : AggregateRoot<DeviceModelProfileId>
{
    private DeviceModelProfile() { }

    public DeviceModelReference DeviceModelId { get; private set; } = null!;

    public DeviceStandardCode Standard { get; private set; }

    public ConnectionProfileId? ConnectionProfileId { get; private set; }

    public DeviceKey? EncryptionKey { get; private set; }

    public DeviceKey? AuthenticationKey { get; private set; }

    public DeviceKey? MasterKey { get; private set; }

    public static DeviceModelProfile Open(DeviceModelReference deviceModelId, DeviceStandardCode standard = DeviceStandardCode.Generic)
    {
        ArgumentNullException.ThrowIfNull(deviceModelId);

        return new DeviceModelProfile
        {
            Id = new DeviceModelProfileId(Guid.CreateVersion7()),
            DeviceModelId = deviceModelId,
            Standard = standard,
        };
    }

    /// <summary>Chooses the standard and the connection profile (null: devices take the default record); raises only on a change.</summary>
    public void Update(DeviceStandardCode standard, ConnectionProfileId? connectionProfileId)
    {
        if (Standard == standard && ConnectionProfileId == connectionProfileId)
        {
            return;
        }

        Standard = standard;
        ConnectionProfileId = connectionProfileId;
        RaiseChanged(encryptionChanged: false, authenticationChanged: false);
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
/// A model profile's standard, connection profile or default keys changed. <c>*Changed</c> means the stored default key now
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
