using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;

/// <summary>
/// A named set of DLMS connection settings that many meter profiles share. At most one live record is the default, the one
/// a profile takes when nothing names another: making a record the default raises <see cref="ConnectionSettingsMadeDefault"/>,
/// whose handler clears the previous default in the same save; <c>ex_connection_settings_one_default</c> is the guarantee.
/// </summary>
public class ConnectionSettings : AggregateRoot<ConnectionSettingsId>
{
    private readonly List<DeviceModelReference> deviceModelIds = [];

    private ConnectionSettings() { }

    public ConnectionSettingsName Name { get; private set; }

    public ClientSap ClientSap { get; private set; }

    public ClientSystemTitle ClientSystemTitle { get; private set; }

    public SecurityPolicy SecurityPolicy { get; private set; }

    public TimeoutSeconds ResponseTimeout { get; private set; }

    public MaxPduSize MaxPduSize { get; private set; }

    public bool IsDefault { get; private set; }

    /// <summary>
    /// The DeviceManagement device models this record is the default for: a device of one of them opens its profile here
    /// rather than on the default record. A model is mapped to at most one live record (<c>ix_connection_settings_model_device_model_id</c>).
    /// </summary>
    public IReadOnlyCollection<DeviceModelReference> DeviceModelIds => deviceModelIds;

    public static ConnectionSettings Create(
        ConnectionSettingsName name,
        ClientSap clientSap,
        ClientSystemTitle clientSystemTitle,
        SecurityPolicy policy,
        TimeoutSeconds responseTimeout,
        MaxPduSize maxPduSize,
        bool isDefault)
    {
        var settings = new ConnectionSettings
        {
            Id = new ConnectionSettingsId(Guid.CreateVersion7()),
            Name = name,
            ClientSap = clientSap,
            ClientSystemTitle = clientSystemTitle,
            SecurityPolicy = policy,
            ResponseTimeout = responseTimeout,
            MaxPduSize = maxPduSize,
        };

        if (isDefault)
        {
            settings.MarkDefault();
        }

        return settings;
    }

    public void Update(
        ConnectionSettingsName name,
        ClientSap clientSap,
        ClientSystemTitle clientSystemTitle,
        SecurityPolicy policy,
        TimeoutSeconds responseTimeout,
        MaxPduSize maxPduSize,
        bool isDefault)
    {
        Name = name;
        ClientSap = clientSap;
        ClientSystemTitle = clientSystemTitle;
        SecurityPolicy = policy;
        ResponseTimeout = responseTimeout;
        MaxPduSize = maxPduSize;

        if (isDefault)
        {
            MarkDefault();
        }
        else
        {
            ClearDefault();
        }
    }

    /// <summary>Makes this record the default; a record that already is raises nothing.</summary>
    public void MarkDefault()
    {
        if (IsDefault)
        {
            return;
        }

        IsDefault = true;
        Raise(new ConnectionSettingsMadeDefault(Guid.CreateVersion7(), DateTime.UtcNow, Id));
    }

    public void ClearDefault() => IsDefault = false;

    /// <summary>Makes this record the default for the model; a model it already holds is left as it is.</summary>
    public void AddModelDefault(DeviceModelReference deviceModelId)
    {
        ArgumentNullException.ThrowIfNull(deviceModelId);

        if (!deviceModelIds.Contains(deviceModelId))
        {
            deviceModelIds.Add(deviceModelId);
        }
    }

    public void RemoveModelDefault(DeviceModelReference deviceModelId) => deviceModelIds.Remove(deviceModelId);

    /// <summary>
    /// Lets every model go. A delete calls it first: a soft delete keeps the owned rows, and the model's unique index would
    /// otherwise hold the model for a record no one sees.
    /// </summary>
    public void ClearModelDefaults() => deviceModelIds.Clear();
}

/// <summary>A record became the default; the previous default, if any, is cleared in the same save.</summary>
public sealed record ConnectionSettingsMadeDefault(Guid Id, DateTime OccurredOnUtc, ConnectionSettingsId SettingsId) : IDomainEvent;

public sealed record ConnectionSettingsId(Guid Value) : IValueObject<Guid>;

/// <summary>DeviceManagement's device model id. The Connector stores the id alone and never reads <c>dm</c>.</summary>
public sealed record DeviceModelReference(Guid Value) : IValueObject<Guid>;

public sealed record ConnectionSettingsName(string Value) : IValueObject<string>
{
    public const int MaxLength = 100;
}

/// <summary>The client service access point the HES associates as (1, the management client, by default).</summary>
public sealed record ClientSap(ushort Value) : IValueObject<ushort>;

/// <summary>The HES's own system title: eight ASCII characters, sent in clear in every ciphered APDU.</summary>
public sealed record ClientSystemTitle(string Value) : IValueObject<string>
{
    public const int Length = 8;

    public bool IsEightAscii => Value is { Length: Length } && Value.All(char.IsAscii);
}

/// <summary>The DLMS security policy, 0 (none) to 3 (authenticated and encrypted).</summary>
public sealed record SecurityPolicy(byte Value) : IValueObject<byte>
{
    public const byte Max = 3;
}

public sealed record TimeoutSeconds(int Value) : IValueObject<int>
{
    public const int Min = 1;

    public const int Max = 600;
}

public sealed record MaxPduSize(ushort Value) : IValueObject<ushort>
{
    public const ushort Min = 64;
}
