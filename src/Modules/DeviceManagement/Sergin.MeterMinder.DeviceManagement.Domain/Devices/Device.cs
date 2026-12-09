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

    /// <summary>Changes the device's id text and model, and publishes the change for the modules that copy them.</summary>
    public void Update(DeviceId deviceId, DeviceModelInternalId deviceModelId, DateTime updatedAtUtc)
    {
        DeviceId = deviceId;
        DeviceModelId = deviceModelId;

        Raise(new DeviceUpdatedDomainEvent(Guid.CreateVersion7(), updatedAtUtc, Id, deviceId, deviceModelId));
    }
}

public sealed record DeviceCreatedDomainEvent(
    Guid Id, DateTime OccurredOnUtc, DeviceIntenralId DeviceId, DeviceId DeviceIdText, DeviceModelInternalId DeviceModelId)
    : IDomainEvent;

public sealed record DeviceUpdatedDomainEvent(
    Guid Id, DateTime OccurredOnUtc, DeviceIntenralId DeviceId, DeviceId DeviceIdText, DeviceModelInternalId DeviceModelId)
    : IDomainEvent;

public sealed record DeviceDeletedDomainEvent(Guid Id, DateTime OccurredOnUtc, DeviceIntenralId DeviceId) : IDomainEvent;

public sealed record DeviceIntenralId(Guid Value) : IValueObject<Guid>;

// MaxLength: the one number CreateDeviceCommandValidator and UpdateDeviceCommandValidator both
// read, so the limit is never repeated as a literal.
public sealed record DeviceId(string Value) : IValueObject<string>
{
    public const int MaxLength = 100;
}
