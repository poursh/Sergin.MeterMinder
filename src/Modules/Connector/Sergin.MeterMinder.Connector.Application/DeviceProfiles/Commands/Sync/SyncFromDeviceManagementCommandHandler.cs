using MediatR;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Devices;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Commands.GetAll;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Times;
using Sergin.SharedKernel.Domain.Localizations;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Sync;

/// <summary>
/// Pages DeviceManagement's lists through their Contracts queries (through <see cref="ISender"/>: the Connector never reads
/// <c>dm</c>, and the caller needs DM's read permissions too): every live device model with its manufacturer's name, then
/// the devices in the caller's current scope. Each is written into the copy of DM's names at the run's own time, taken
/// before the first read, so a row an event wrote after that time is newer and kept; the sync never removes or tombstones
/// a row. Then it opens a Pending profile, as <c>DeviceCreatedConsumer</c> would have, for every listed device that has
/// none: on its model's settings or else the default record, with the name pre-filled when the device id is a free FID2
/// name. A device with a profile, live or retired, or with a tombstone gets none, which is what makes a second run open
/// nothing.
/// <para>
/// All or nothing, in one save: a list query refused (no permission, a validation error) returns its errors; a device with
/// neither model settings nor a default record refuses the run with a validation error; and a run that another writer
/// overtakes before its save (a profile opened or named, a copied row inserted) is a conflict error, after which a second
/// run does what is still to do.
/// </para>
/// </summary>
internal sealed class SyncFromDeviceManagementCommandHandler(
    ISender sender,
    IDateTimeProvider clock,
    IConnectorUnitOfWork unitOfWork,
    IDeviceProfileRepository profiles,
    IConnectionProfileRepository settings,
    IDeviceRepository copy)
    : ICommandHandler<SyncFromDeviceManagementCommand, SyncFromDeviceManagementCommandResponse>
{
    private const int PageSize = 500;

    private const string ChangedMeanwhileCode = "DeviceProfiles.ChangedMeanwhile";

    public async Task<ErrorOr<SyncFromDeviceManagementCommandResponse>> Handle(
        SyncFromDeviceManagementCommand request, CancellationToken cancellationToken)
    {
        DateTime syncedAtUtc = clock.UtcNow;
        var writer = new DeviceCopyWriter(copy);

        ErrorOr<int> models = await CopyModelsAsync(writer, syncedAtUtc, cancellationToken);

        if (models.IsError)
        {
            return models.Errors;
        }

        ErrorOr<(int Copied, List<GetDeviceListItem> Missing)> devices = await CopyDevicesAsync(writer, syncedAtUtc, cancellationToken);

        if (devices.IsError)
        {
            return devices.Errors;
        }

        ErrorOr<int> opened = await OpenProfilesAsync(devices.Value.Missing, cancellationToken);

        if (opened.IsError)
        {
            return opened.Errors;
        }

        // The checks above are advisory: a DeviceCreated delivery may open a profile, take a pre-filled name or insert a
        // copied row before this save, and a unique index or primary key refuses it. Then the run saves nothing and asks to
        // be run again, which skips what was written meanwhile.
        if (!await unitOfWork.TrySaveSyncAsync(cancellationToken))
        {
            return Error.Conflict(
                ChangedMeanwhileCode, DeviceProfileTexts.ChangedMeanwhile.Default, ErrorText.Of(DeviceProfileTexts.ChangedMeanwhile.Key.Value));
        }

        return new SyncFromDeviceManagementCommandResponse(devices.Value.Copied, models.Value, opened.Value);
    }

    private async Task<ErrorOr<int>> CopyModelsAsync(DeviceCopyWriter writer, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        int copied = 0;
        int page = 1;
        bool more = true;

        // One write per manufacturer per run: its models span pages, and a second Insert of the same new row would be
        // refused by the change tracker.
        HashSet<ManufacturerReference> manufacturersWritten = [];

        while (more)
        {
            ErrorOr<ListQueryResponse<GetAllDeviceModelsListItem>> listed =
                await sender.Send(new GetAllDeviceModelsQueryCommand(Paggination.Create(PageSize, page)), cancellationToken);

            if (listed.IsError)
            {
                return listed.Errors;
            }

            IReadOnlyCollection<GetAllDeviceModelsListItem> items = listed.Value.Data;
            IReadOnlyDictionary<DeviceModelReference, DeviceModel> existingModels =
                await copy.GetModelsAsync([.. items.Select(item => new DeviceModelReference(item.Id))], cancellationToken);
            IReadOnlyDictionary<ManufacturerReference, Manufacturer> existingManufacturers =
                await copy.GetManufacturersAsync([.. items.Select(item => new ManufacturerReference(item.ManufacturerId)).Distinct()], cancellationToken);

            foreach (GetAllDeviceModelsListItem item in items)
            {
                var modelId = new DeviceModelReference(item.Id);
                var manufacturerId = new ManufacturerReference(item.ManufacturerId);

                if (writer.WriteModel(existingModels.GetValueOrDefault(modelId), modelId, item.Name, manufacturerId, syncedAtUtc))
                {
                    copied++;
                }

                if (manufacturersWritten.Add(manufacturerId))
                {
                    writer.WriteManufacturer(
                        existingManufacturers.GetValueOrDefault(manufacturerId), manufacturerId, item.ManufacturerName, syncedAtUtc);
                }
            }

            more = items.Count == PageSize && (long)page * PageSize < listed.Value.Total;
            page++;
        }

        return copied;
    }

    private async Task<ErrorOr<(int Copied, List<GetDeviceListItem> Missing)>> CopyDevicesAsync(
        DeviceCopyWriter writer, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        int copied = 0;
        List<GetDeviceListItem> missing = [];
        int page = 1;
        bool more = true;

        while (more)
        {
            ErrorOr<ListQueryResponse<GetDeviceListItem>> listed =
                await sender.Send(new GetDeviceListQueryCommand(Paggination.Create(PageSize, page)), cancellationToken);

            if (listed.IsError)
            {
                return listed.Errors;
            }

            IReadOnlyCollection<GetDeviceListItem> devices = listed.Value.Data;
            IReadOnlyCollection<DeviceReference> ids = [.. devices.Select(device => new DeviceReference(device.Id))];
            IReadOnlySet<DeviceReference> excluded = await profiles.WithProfileOrRetiredAsync(ids, cancellationToken);
            IReadOnlyDictionary<DeviceReference, Device> existing = await copy.GetDevicesAsync(ids, cancellationToken);

            foreach (GetDeviceListItem device in devices)
            {
                var id = new DeviceReference(device.Id);

                if (writer.WriteDevice(
                    existing.GetValueOrDefault(id), id, device.DeviceId, new DeviceModelReference(device.DeviceModelId), syncedAtUtc))
                {
                    copied++;
                }

                if (!excluded.Contains(id))
                {
                    missing.Add(device);
                }
            }

            more = devices.Count == PageSize && (long)page * PageSize < listed.Value.Total;
            page++;
        }

        return (copied, missing);
    }

    private async Task<ErrorOr<int>> OpenProfilesAsync(List<GetDeviceListItem> missing, CancellationToken cancellationToken)
    {
        Dictionary<Guid, ConnectionProfileId?> settingsByModel = [];
        HashSet<string> namesTaken = new(StringComparer.Ordinal);
        List<DeviceProfile> opened = [];

        foreach (GetDeviceListItem device in missing)
        {
            if (!settingsByModel.TryGetValue(device.DeviceModelId, out ConnectionProfileId? settingsId))
            {
                settingsId = (await settings.GetForModelAsync(device.DeviceModelId, cancellationToken)
                    ?? await settings.GetDefaultAsync(cancellationToken))?.Id;
                settingsByModel[device.DeviceModelId] = settingsId;
            }

            if (settingsId is null)
            {
                return Error.Validation(
                    nameof(DeviceProfile.ConnectionProfileId), DeviceProfileTexts.NoSettings.Default, ErrorText.Of(DeviceProfileTexts.NoSettings.Key.Value));
            }

            opened.Add(DeviceProfile.Open(new DeviceReference(device.Id), settingsId, await NameFromAsync(device.DeviceId, namesTaken, cancellationToken)));
        }

        foreach (DeviceProfile profile in opened)
        {
            profiles.Insert(profile);
        }

        return opened.Count;
    }

    // As DeviceCreatedConsumer: a name another live profile holds, or one this run already gave, is left out.
    private async Task<LogicalDeviceName?> NameFromAsync(string deviceIdText, HashSet<string> namesTaken, CancellationToken cancellationToken)
    {
        if (!Fid2Standard.IsFid2Name(deviceIdText) || namesTaken.Contains(deviceIdText))
        {
            return null;
        }

        var name = new LogicalDeviceName(deviceIdText);

        if (await profiles.IsTakenAsync(name, cancellationToken))
        {
            return null;
        }

        namesTaken.Add(deviceIdText);
        return name;
    }
}
