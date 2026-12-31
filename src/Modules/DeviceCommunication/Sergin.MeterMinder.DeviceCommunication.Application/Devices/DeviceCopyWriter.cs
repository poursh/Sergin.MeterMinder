using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Devices;

/// <summary>
/// Writes one change into the copy of DeviceManagement's names: inserts the row when there is none, else applies the change
/// by the row's own rule (newest source time wins; a removed model takes nothing more). Each method returns whether it wrote.
/// The caller loads the row, so a batch can load many at once.
/// </summary>
internal sealed class DeviceCopyWriter(IDeviceRepository copy)
{
    public bool WriteDevice(Device? existing, DeviceReference id, string deviceIdText, DeviceModelReference modelId, DateTime occurredOnUtc)
    {
        if (existing is not null)
        {
            return existing.Apply(deviceIdText, modelId, occurredOnUtc);
        }

        copy.Insert(Device.Record(id, deviceIdText, modelId, occurredOnUtc));

        return true;
    }

    /// <param name="kind">The model's kind, or null when the source does not say (a rename).</param>
    public bool WriteModel(
        DeviceModel? existing,
        DeviceModelReference id,
        string name,
        ManufacturerReference manufacturerId,
        DeviceKind? kind,
        DateTime occurredOnUtc)
    {
        if (existing is not null)
        {
            bool kindTaken = kind is { } known && existing.TakeKind(known);

            return existing.Apply(name, manufacturerId, occurredOnUtc) || kindTaken;
        }

        copy.Insert(DeviceModel.Record(id, name, manufacturerId, occurredOnUtc, kind ?? DeviceKind.Meter));

        return true;
    }

    public bool WriteRemovedModel(
        DeviceModel? existing, DeviceModelReference id, string name, ManufacturerReference manufacturerId, DateTime occurredOnUtc)
    {
        if (existing is not null)
        {
            return existing.MarkRemoved(occurredOnUtc);
        }

        copy.Insert(DeviceModel.RecordRemoved(id, name, manufacturerId, occurredOnUtc));

        return true;
    }

    public bool WriteFirmware(
        FirmwareVersion? existing, FirmwareVersionReference id, DeviceModelReference modelId, string version, DateTime occurredOnUtc)
    {
        if (existing is not null)
        {
            return existing.Apply(modelId, version, occurredOnUtc);
        }

        copy.Insert(FirmwareVersion.Record(id, modelId, version, occurredOnUtc));

        return true;
    }

    public bool WriteRemovedFirmware(
        FirmwareVersion? existing, FirmwareVersionReference id, DeviceModelReference modelId, DateTime occurredOnUtc)
    {
        if (existing is not null)
        {
            return existing.MarkRemoved(occurredOnUtc);
        }

        copy.Insert(FirmwareVersion.RecordRemoved(id, modelId, occurredOnUtc));

        return true;
    }

    public bool WriteManufacturer(Manufacturer? existing, ManufacturerReference id, string name, DateTime occurredOnUtc)
    {
        if (existing is not null)
        {
            return existing.Apply(name, occurredOnUtc);
        }

        copy.Insert(Manufacturer.Record(id, name, occurredOnUtc));

        return true;
    }
}
