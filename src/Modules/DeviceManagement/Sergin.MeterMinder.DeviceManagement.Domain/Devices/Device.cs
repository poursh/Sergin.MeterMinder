using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceManagement.Domain.Devices;

public class Device : AggregateRoot<DeviceIntenralId>
{
    private Device() { }

    public DeviceId DeviceId { get; private set; }

    // A reference across the aggregate boundary to an entity inside Manufacturer. The manufacturer itself is
    // reachable only through the model — Device deliberately does not store it twice.
    public DeviceModelInternalId DeviceModelId { get; private set; }

    // The firmware version the device is expected to run: a live version of DeviceModelId's model, or none. A
    // reference across the aggregate boundary, like DeviceModelId, so only the id is held.
    public FirmwareVersionId? ExpectedFirmwareId { get; private set; }

    // The gateway the meter is registered under, or none. Another device, so only the id is held; that it is a gateway, and
    // this device a meter, is checked by the command validators, since the kind belongs to the model.
    public DeviceIntenralId? GatewayId { get; private set; }

    public static Device Create(DeviceId deviceId, DeviceModelInternalId deviceModelId, DateTime createdAtUtc)
    {
        var device = new Device
        {
            Id = new DeviceIntenralId(Guid.CreateVersion7()),
            DeviceId = deviceId,
            DeviceModelId = deviceModelId
        };

        device.Raise(new DeviceCreatedDomainEvent(Guid.CreateVersion7(), createdAtUtc, device.Id, deviceId, deviceModelId));

        return device;
    }

    /// <summary>
    /// Records that the device is about to be deleted. The delete itself is the repository's <c>Remove</c> (a soft
    /// delete); this only raises the event, so call it before <c>Remove</c> in the same save.
    /// </summary>
    public void MarkDeleted(DateTime deletedAtUtc) =>
        Raise(new DeviceDeletedDomainEvent(Guid.CreateVersion7(), deletedAtUtc, Id));

    /// <summary>
    /// Changes the device's id text and model, and publishes the change for the modules that copy them. A new model
    /// clears the expected firmware, which belonged to the old one.
    /// </summary>
    public void Update(DeviceId deviceId, DeviceModelInternalId deviceModelId, DateTime updatedAtUtc)
    {
        if (deviceModelId != DeviceModelId)
        {
            ExpectedFirmwareId = null;
        }

        DeviceId = deviceId;
        DeviceModelId = deviceModelId;

        Raise(new DeviceUpdatedDomainEvent(Guid.CreateVersion7(), updatedAtUtc, Id, deviceId, deviceModelId, ExpectedFirmwareId));
    }

    /// <summary>
    /// Sets, or with <see langword="null"/> clears, the firmware version the device is expected to run. That the
    /// version is a live one of the device's model is checked by <c>SetDeviceExpectedFirmwareCommandValidator</c>.
    /// </summary>
    public void SetExpectedFirmware(FirmwareVersionId? firmwareId, DateTime changedAtUtc)
    {
        ExpectedFirmwareId = firmwareId;

        Raise(new DeviceExpectedFirmwareSetDomainEvent(Guid.CreateVersion7(), changedAtUtc, Id, firmwareId));
    }

    /// <summary>Records the meter under a gateway. Raises the change only when the gateway is another one.</summary>
    public void RegisterUnder(DeviceIntenralId gatewayId, DateTime changedAtUtc)
    {
        Guard.Against.Null(gatewayId);

        SetGateway(gatewayId, changedAtUtc);
    }

    /// <summary>Takes the meter from its gateway. Raises nothing for a meter that is under none.</summary>
    public void Unregister(DateTime changedAtUtc) => SetGateway(null, changedAtUtc);

    private void SetGateway(DeviceIntenralId? gatewayId, DateTime changedAtUtc)
    {
        if (gatewayId == GatewayId)
        {
            return;
        }

        GatewayId = gatewayId;

        Raise(new DeviceGatewaySetDomainEvent(Guid.CreateVersion7(), changedAtUtc, Id, gatewayId));
    }
}

public sealed record DeviceCreatedDomainEvent(
    Guid Id, DateTime OccurredOnUtc, DeviceIntenralId DeviceId, DeviceId DeviceIdText, DeviceModelInternalId DeviceModelId,
    FirmwareVersionId? ExpectedFirmwareId = null)
    : IDomainEvent;

public sealed record DeviceUpdatedDomainEvent(
    Guid Id, DateTime OccurredOnUtc, DeviceIntenralId DeviceId, DeviceId DeviceIdText, DeviceModelInternalId DeviceModelId,
    FirmwareVersionId? ExpectedFirmwareId = null)
    : IDomainEvent;

public sealed record DeviceExpectedFirmwareSetDomainEvent(
    Guid Id, DateTime OccurredOnUtc, DeviceIntenralId DeviceId, FirmwareVersionId? ExpectedFirmwareId) : IDomainEvent;

public sealed record DeviceGatewaySetDomainEvent(
    Guid Id, DateTime OccurredOnUtc, DeviceIntenralId DeviceId, DeviceIntenralId? GatewayId) : IDomainEvent;

public sealed record DeviceDeletedDomainEvent(Guid Id, DateTime OccurredOnUtc, DeviceIntenralId DeviceId) : IDomainEvent;

public sealed record DeviceIntenralId(Guid Value) : IValueObject<Guid>;

// MaxLength: the one number CreateDeviceCommandValidator and UpdateDeviceCommandValidator both
// read, so the limit is never repeated as a literal.
public sealed record DeviceId(string Value) : IValueObject<string>
{
    public const int MaxLength = 100;
}
