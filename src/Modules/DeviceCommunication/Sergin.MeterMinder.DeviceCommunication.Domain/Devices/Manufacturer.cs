using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

/// <summary>
/// Device Communication's copy of a DeviceManagement manufacturer's name, one row per manufacturer so a rename touches one row.
/// Written from the manufacturer's own updates and from every model event, which carries the name; a newer event wins.
/// </summary>
public sealed class Manufacturer
{
    private Manufacturer() { }

    public ManufacturerReference ManufacturerId { get; private set; } = null!;

    public string Name { get; private set; } = string.Empty;

    public DateTime SourceOccurredAtUtc { get; private set; }

    public static Manufacturer Record(ManufacturerReference id, string name, DateTime occurredOnUtc)
        => new() { ManufacturerId = id, Name = name, SourceOccurredAtUtc = SourceTime.Of(occurredOnUtc) };

    /// <summary>Takes the event's name when it is newer than the copy; returns whether it did.</summary>
    public bool Apply(string name, DateTime occurredOnUtc)
    {
        DateTime at = SourceTime.Of(occurredOnUtc);

        if (at <= SourceOccurredAtUtc)
        {
            return false;
        }

        Name = name;
        SourceOccurredAtUtc = at;

        return true;
    }
}

/// <summary>A DeviceManagement manufacturer's id, as the Connector holds it.</summary>
public sealed record ManufacturerReference(Guid Value) : IValueObject<Guid>;
