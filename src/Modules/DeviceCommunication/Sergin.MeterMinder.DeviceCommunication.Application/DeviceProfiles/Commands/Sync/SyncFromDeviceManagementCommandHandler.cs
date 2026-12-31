using MediatR;
using Microsoft.Extensions.Logging;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Commands.GetAll;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetAll;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Application.Times;
using Sergin.SharedKernel.Domain.Localizations;
using DmDeviceKind = Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels.DeviceKind;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Sync;

/// <summary>
/// Pages DeviceManagement's lists through their Contracts queries (through <see cref="ISender"/>: the Connector never reads
/// <c>dm</c>, and the caller needs DM's read permissions too): every live device model with its manufacturer's name, every
/// live firmware version, then the devices in the caller's current scope, with the firmware each expects and the gateway each
/// is under. Each is written into the copy of DM's names at the run's own time, taken
/// before the first read, so a row an event wrote after that time is newer and kept; the sync never removes or tombstones
/// a row. Then it opens a profile, as <c>DeviceCreatedConsumer</c> would have, for every listed device that has none: on its
/// model, with the name pre-filled when the model's standard reads a free one from the device id. A device with a profile,
/// live or retired, or with a tombstone gets none, which is what makes a second run open nothing. Last, it re-runs readiness
/// for every live profile, so a row an older build left (no model, a status the old rule gave) is judged by today's rule.
/// <para>
/// A task over the profiles' collection, run in the background as the user who started it, in the run's scope. All or
/// nothing, in one save: a list query refused (no permission, a validation error) returns its errors, which fail the run;
/// and an attempt that another writer overtakes before its save (a profile opened or named, a copied row inserted) is an
/// <see cref="ErrorType.Unexpected"/> error, which the task retries, and the next attempt does what is still to do.
/// </para>
/// <para>
/// Progress is reported per page: the models take the first <see cref="ModelsShare"/> percent, the firmware versions up to <see cref="FirmwareShare"/>, the devices up to
/// <see cref="DevicesDone"/>, and the save the rest. What the run copied and opened is logged, since a task answers no
/// response.
/// </para>
/// </summary>
internal sealed partial class SyncFromDeviceManagementCommandHandler(
    ISender sender,
    IDateTimeProvider clock,
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDeviceProfileRepository profiles,
    IDeviceRepository copy,
    IDeviceModelProfileRepository modelProfiles,
    DeviceStandardRegistry standards,
    DeviceProfileReassessor reassessor,
    DeviceProfileNameFiller names,
    ITaskProgress progress,
    ILogger<SyncFromDeviceManagementCommandHandler> logger)
    : ICommandHandler<SyncFromDeviceManagementCommand>
{
    private const int PageSize = 500;

    private const int ModelsShare = 15;

    private const int FirmwareShare = 20;

    private const int DevicesDone = 90;

    private const string ChangedMeanwhileCode = "DeviceProfiles.ChangedMeanwhile";

    public async Task<ErrorOr<Success>> Handle(
        SyncFromDeviceManagementCommand request, CancellationToken cancellationToken)
    {
        DateTime syncedAtUtc = clock.UtcNow;
        var writer = new DeviceCopyWriter(copy);

        ErrorOr<(int Copied, int ProfilesOpened)> models = await CopyModelsAsync(writer, syncedAtUtc, cancellationToken);

        if (models.IsError)
        {
            return models.Errors;
        }

        ErrorOr<int> firmware = await CopyFirmwareAsync(writer, syncedAtUtc, cancellationToken);

        if (firmware.IsError)
        {
            return firmware.Errors;
        }

        ErrorOr<CopiedDevices> devices = await CopyDevicesAsync(writer, syncedAtUtc, cancellationToken);

        if (devices.IsError)
        {
            return devices.Errors;
        }

        await FillModelsAsync(devices.Value.ModelOf, cancellationToken);

        int opened = await OpenProfilesAsync(devices.Value.Missing, syncedAtUtc, cancellationToken);

        await ReassessLiveProfilesAsync(devices.Value, syncedAtUtc, cancellationToken);
        await progress.KeepAliveAsync(cancellationToken);

        // The checks above are advisory: a DeviceCreated delivery may open a profile, take a pre-filled name or insert a
        // copied row before this save, and a unique index or primary key refuses it. Then the attempt saves nothing, and
        // the error is Unexpected so the task retries it: the next attempt skips what was written meanwhile.
        if (!await unitOfWork.TrySaveSyncAsync(cancellationToken))
        {
            return Error.Unexpected(
                ChangedMeanwhileCode,
                DeviceProfileTexts.ChangedMeanwhile.Default,
                ErrorText.Of(DeviceProfileTexts.ChangedMeanwhile.Key.Value));
        }

        await progress.ReportAsync(100, cancellationToken);
        LogSynced(logger, devices.Value.Copied, models.Value.Copied, firmware.Value, opened, models.Value.ProfilesOpened);
        return Result.Success;
    }

    [LoggerMessage(EventName = "device-communication.sync.completed", Level = LogLevel.Information,
        Message = "device-communication.sync.completed: copied {DevicesCopied} devices, {ModelsCopied} models and {FirmwareCopied} firmware versions; opened {ProfilesOpened} device profiles and {ModelProfilesOpened} device model profiles.")]
    private static partial void LogSynced(
        ILogger logger, int devicesCopied, int modelsCopied, int firmwareCopied, int profilesOpened, int modelProfilesOpened);

    /// <summary>The percent to report after <paramref name="page"/> of a stage: each stage starts where the one before ended.</summary>
    internal static int Percent(SyncStage stage, int page, long total) => stage switch
    {
        SyncStage.Models => PercentOf(0, ModelsShare, page, total),
        SyncStage.Firmware => PercentOf(ModelsShare, FirmwareShare, page, total),
        SyncStage.Devices => PercentOf(FirmwareShare, DevicesDone, page, total),
        _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, null),
    };

    /// <summary>The stages that report progress, in the order the run takes them.</summary>
    internal enum SyncStage
    {
        Models,
        Firmware,
        Devices,
    }

    // The share of [from, to] that the pages read so far cover of total.
    private static int PercentOf(int from, int to, int page, long total) =>
        total <= 0 ? to : from + (int)((to - from) * Math.Min(1d, (double)page * PageSize / total));

    private async Task<ErrorOr<(int Copied, int ProfilesOpened)>> CopyModelsAsync(
        DeviceCopyWriter writer, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        int copied = 0;
        int profilesOpened = 0;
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

            IReadOnlyDictionary<DeviceModelReference, DeviceModelProfile> existingProfiles =
                await modelProfiles.GetByModelsAsync([.. items.Select(item => new DeviceModelReference(item.Id))], cancellationToken);

            foreach (GetAllDeviceModelsListItem item in items)
            {
                var modelId = new DeviceModelReference(item.Id);
                var manufacturerId = new ManufacturerReference(item.ManufacturerId);

                if (writer.WriteModel(existingModels.GetValueOrDefault(modelId), modelId, item.Name, manufacturerId, KindOf(item.Kind), syncedAtUtc))
                {
                    copied++;
                }

                // DM lists the model live; a copy that says it was removed is an event the run has not caught up with, and
                // the sync opens nothing for it.
                if (!existingProfiles.ContainsKey(modelId) && existingModels.GetValueOrDefault(modelId) is not { RemovedAtUtc: not null })
                {
                    modelProfiles.Insert(DeviceModelProfile.Open(modelId));
                    profilesOpened++;
                }

                if (manufacturersWritten.Add(manufacturerId))
                {
                    writer.WriteManufacturer(
                        existingManufacturers.GetValueOrDefault(manufacturerId), manufacturerId, item.ManufacturerName, syncedAtUtc);
                }
            }

            more = items.Count == PageSize && (long)page * PageSize < listed.Value.Total;
            await progress.ReportAsync(Percent(SyncStage.Models, page, listed.Value.Total), cancellationToken);
            page++;
        }

        return (copied, profilesOpened);
    }

    private static DeviceKind KindOf(DmDeviceKind kind) => kind switch
    {
        DmDeviceKind.Meter => DeviceKind.Meter,
        DmDeviceKind.Gateway => DeviceKind.Gateway,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown device kind."),
    };

    // By the gateway's id: its device id text is null also when the gateway is deleted or out of the caller's reach, and the
    // meter is still under it.
    private static DeviceReference? RegisteredGateway(GetDeviceListItem device)
        => device.GatewayId is { } gatewayId ? new DeviceReference(gatewayId) : null;

    private async Task<ErrorOr<int>> CopyFirmwareAsync(DeviceCopyWriter writer, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        int copied = 0;
        int page = 1;
        bool more = true;
        HashSet<FirmwareVersionReference> written = [];

        while (more)
        {
            ErrorOr<ListQueryResponse<GetAllFirmwareVersionsListItem>> listed =
                await sender.Send(new GetAllFirmwareVersionsQueryCommand(Paggination.Create(PageSize, page)), cancellationToken);

            if (listed.IsError)
            {
                return listed.Errors;
            }

            IReadOnlyCollection<GetAllFirmwareVersionsListItem> items = listed.Value.Data;
            IReadOnlyDictionary<FirmwareVersionReference, FirmwareVersion> existing =
                await copy.GetFirmwareVersionsAsync([.. items.Select(item => new FirmwareVersionReference(item.Id))], cancellationToken);

            foreach (GetAllFirmwareVersionsListItem item in items)
            {
                var id = new FirmwareVersionReference(item.Id);

                // A page can overlap the next when versions are added meanwhile; a second Insert of a new row would be refused.
                if (written.Add(id)
                    && writer.WriteFirmware(existing.GetValueOrDefault(id), id, new DeviceModelReference(item.DeviceModelId), item.Version, syncedAtUtc))
                {
                    copied++;
                }
            }

            more = items.Count == PageSize && (long)page * PageSize < listed.Value.Total;
            await progress.ReportAsync(Percent(SyncStage.Firmware, page, listed.Value.Total), cancellationToken);
            page++;
        }

        return copied;
    }

    private sealed record CopiedDevices(
        int Copied,
        List<GetDeviceListItem> Missing,
        Dictionary<DeviceReference, DeviceModelReference> ModelOf,
        Dictionary<DeviceReference, string> TextOf,
        Dictionary<DeviceReference, FirmwareVersionReference?> ExpectedOf,
        Dictionary<DeviceReference, DeviceReference?> GatewayOf);

    private async Task<ErrorOr<CopiedDevices>> CopyDevicesAsync(
        DeviceCopyWriter writer, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        int copied = 0;
        List<GetDeviceListItem> missing = [];
        Dictionary<DeviceReference, DeviceModelReference> modelOf = [];
        Dictionary<DeviceReference, string> textOf = [];
        Dictionary<DeviceReference, FirmwareVersionReference?> expectedOf = [];
        Dictionary<DeviceReference, DeviceReference?> gatewayOf = [];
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
                modelOf[id] = new DeviceModelReference(device.DeviceModelId);
                textOf[id] = device.DeviceId;
                expectedOf[id] = device.ExpectedFirmwareId is { } expectedId ? new FirmwareVersionReference(expectedId) : null;
                gatewayOf[id] = RegisteredGateway(device);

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
            await progress.ReportAsync(Percent(SyncStage.Devices, page, listed.Value.Total), cancellationToken);
            page++;
        }

        return new CopiedDevices(copied, missing, modelOf, textOf, expectedOf, gatewayOf);
    }

    // A profile opened before the model was recorded gets it from the copy of its device, else (a device the run inserted
    // into the copy, which a query cannot see yet) from what DM just listed. A device neither knows keeps none.
    private async Task FillModelsAsync(Dictionary<DeviceReference, DeviceModelReference> listed, CancellationToken cancellationToken)
    {
        IReadOnlyCollection<DeviceProfile> without = await profiles.GetLiveWithoutModelAsync(cancellationToken);

        if (without.Count == 0)
        {
            return;
        }

        IReadOnlyDictionary<DeviceReference, Device> copied = await copy.GetDevicesAsync([.. without.Select(p => p.DeviceId)], cancellationToken);

        foreach (DeviceProfile profile in without)
        {
            if (copied.TryGetValue(profile.DeviceId, out Device? device))
            {
                profile.AttachToModel(device.DeviceModelId);
            }
            else if (listed.TryGetValue(profile.DeviceId, out DeviceModelReference? modelId))
            {
                profile.AttachToModel(modelId);
            }
        }
    }

    private async Task<int> OpenProfilesAsync(List<GetDeviceListItem> missing, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<DeviceModelReference, DeviceModelProfile> models =
            await modelProfiles.GetByModelsAsync([.. missing.Select(device => new DeviceModelReference(device.DeviceModelId)).Distinct()], cancellationToken);
        HashSet<string> namesTaken = new(StringComparer.Ordinal);
        List<DeviceProfile> opened = [];

        foreach (GetDeviceListItem device in missing)
        {
            var modelId = new DeviceModelReference(device.DeviceModelId);
            LogicalDeviceName? name = await NameFromAsync(models.GetValueOrDefault(modelId), device.DeviceId, namesTaken, cancellationToken);

            var profile = DeviceProfile.Open(
                new DeviceReference(device.Id),
                modelId,
                name,
                device.ExpectedFirmwareId is { } expectedId ? new FirmwareVersionReference(expectedId) : null,
                syncedAtUtc);
            profile.ApplyGateway(RegisteredGateway(device), syncedAtUtc);
            opened.Add(profile);
        }

        foreach (DeviceProfile profile in opened)
        {
            profiles.Insert(profile);
        }

        return opened.Count;
    }

    // As DeviceCreatedConsumer: a name another live profile holds, or one this run already gave, is left out.
    private async Task<LogicalDeviceName?> NameFromAsync(
        DeviceModelProfile? model, string deviceIdText, HashSet<string> namesTaken, CancellationToken cancellationToken)
    {
        LogicalDeviceName? name = standards.GetOrGeneric(model?.Standard).NameFromDeviceId(deviceIdText);

        if (name is null || namesTaken.Contains(name.Value) || await profiles.IsTakenAsync(name, cancellationToken))
        {
            return null;
        }

        namesTaken.Add(name.Value);
        return name;
    }

    // The profiles opened above are judged in the save, by the handler of the event Open raises; these are the ones already
    // stored, whatever rule last judged them. An unnamed one on a model whose standard derives the title is named from its
    // device id text first, when that is a free name of the standard (the names the run's new profiles took are not free).
    // One batch: the holders of the titles are asked for once.
    private async Task ReassessLiveProfilesAsync(CopiedDevices devices, DateTime syncedAtUtc, CancellationToken cancellationToken)
    {
        IReadOnlyCollection<DeviceProfile> live = await profiles.GetLiveAsync(cancellationToken);
        IReadOnlyDictionary<DeviceModelReference, DeviceModelProfile> models = await modelProfiles.GetByModelsAsync(
            [.. live.Select(profile => profile.DeviceModelId).OfType<DeviceModelReference>().Distinct()], cancellationToken);

        // The firmware each listed device expects and the gateway it is under, each taken when newer than what an event last
        // wrote (the run's own time is the source time). The firmware moves neither readiness nor the keys; a changed gateway
        // clears the address, and the batch below judges it.
        foreach (DeviceProfile profile in live)
        {
            if (devices.ExpectedOf.TryGetValue(profile.DeviceId, out FirmwareVersionReference? expected))
            {
                profile.ApplyExpectedFirmware(expected, syncedAtUtc);
            }

            if (devices.GatewayOf.TryGetValue(profile.DeviceId, out DeviceReference? gateway))
            {
                profile.ApplyGateway(gateway, syncedAtUtc);
            }
        }

        List<DeviceProfileToJudge> batch =
        [
            .. live.Select(profile => new DeviceProfileToJudge(
                profile, profile.DeviceModelId is { } modelId ? models.GetValueOrDefault(modelId) : null)),
        ];

        await names.FillAsync(batch, devices.TextOf, cancellationToken);
        await reassessor.ReassessCompleteAsync(batch, cancellationToken);
    }
}
