using MediatR;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetList;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Domain.Localizations;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.OpenMissing;

/// <summary>
/// Pages DeviceManagement's device list in the caller's current scope (its Contracts query, through <see cref="ISender"/>:
/// the Connector never reads <c>dm</c>, and the caller needs the device read permission there too) and opens a Pending
/// profile, as <c>DeviceCreatedConsumer</c> would have, for every device that has none: on its model's settings or else
/// the default record, with the name pre-filled when the device id is a free FID2 name. A device with a profile, live or
/// retired, or with a tombstone gets none, which is what makes a second run open nothing.
/// <para>
/// All or nothing: when some device has neither model settings nor a default record to open on, the run is refused with a
/// validation error and opens nothing. So is a run that a profile opened elsewhere overtakes before its save: a conflict
/// error, after which a second run opens what is still missing.
/// </para>
/// </summary>
internal sealed class OpenMissingDeviceProfilesCommandHandler(
    ISender sender,
    IConnectorUnitOfWork unitOfWork,
    IDeviceProfileRepository profiles,
    IConnectionProfileRepository settings)
    : ICommandHandler<OpenMissingDeviceProfilesCommand, OpenMissingDeviceProfilesCommandResponse>
{
    private const int PageSize = 500;

    private const string OpenedMeanwhileCode = "DeviceProfiles.OpenedMeanwhile";

    public async Task<ErrorOr<OpenMissingDeviceProfilesCommandResponse>> Handle(
        OpenMissingDeviceProfilesCommand request, CancellationToken cancellationToken)
    {
        ErrorOr<List<GetDeviceListItem>> missing = await MissingDevicesAsync(cancellationToken);

        if (missing.IsError)
        {
            return missing.Errors;
        }

        Dictionary<Guid, ConnectionProfileId?> settingsByModel = [];
        HashSet<string> namesTaken = new(StringComparer.Ordinal);
        List<DeviceProfile> opened = [];

        foreach (GetDeviceListItem device in missing.Value)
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

        // The check above is advisory: a DeviceCreated delivery may open a profile, or take a pre-filled name, before this
        // save, and the unique indexes refuse it. Then the run saves nothing and asks to be run again, which skips the
        // profiles opened meanwhile.
        if (!await unitOfWork.TrySaveDeviceProfilesAsync(cancellationToken))
        {
            return Error.Conflict(
                OpenedMeanwhileCode, DeviceProfileTexts.OpenedMeanwhile.Default, ErrorText.Of(DeviceProfileTexts.OpenedMeanwhile.Key.Value));
        }

        return new OpenMissingDeviceProfilesCommandResponse(opened.Count);
    }

    private async Task<ErrorOr<List<GetDeviceListItem>>> MissingDevicesAsync(CancellationToken cancellationToken)
    {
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
            IReadOnlySet<DeviceReference> excluded =
                await profiles.WithProfileOrRetiredAsync([.. devices.Select(device => new DeviceReference(device.Id))], cancellationToken);

            missing.AddRange(devices.Where(device => !excluded.Contains(new DeviceReference(device.Id))));

            more = devices.Count == PageSize && (long)page * PageSize < listed.Value.Total;
            page++;
        }

        return missing;
    }

    // As DeviceCreatedConsumer: a name another live profile holds, or one this run already gave, is left out.
    private async Task<LogicalDeviceName?> NameFromAsync(string deviceIdText, HashSet<string> namesTaken, CancellationToken cancellationToken)
    {
        if (!LogicalDeviceName.IsValid(deviceIdText) || namesTaken.Contains(deviceIdText))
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
