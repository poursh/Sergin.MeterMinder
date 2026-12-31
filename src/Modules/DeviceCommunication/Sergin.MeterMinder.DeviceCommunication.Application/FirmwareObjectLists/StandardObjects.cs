using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists;

/// <summary>The objects the device standard of a firmware version's model lists: what a new object list may start from.</summary>
internal sealed class StandardObjects(IDeviceRepository copy, IDeviceModelProfileRepository models, DeviceStandardRegistry standards)
{
    /// <summary>The rows, for the kind of device the model is; none when the version, its model or the model's profile is not live, or the standard lists nothing.</summary>
    public async Task<IReadOnlyList<CosemObjectRow>> OfAsync(FirmwareVersionReference firmware, CancellationToken cancellationToken)
    {
        if (await copy.GetFirmwareAsync(firmware, cancellationToken) is not { RemovedAtUtc: null } version
            || await copy.GetModelAsync(version.DeviceModelId, cancellationToken) is not { RemovedAtUtc: null } model
            || await models.GetByModelAsync(version.DeviceModelId, cancellationToken) is not { } profile
            || !standards.TryGet(profile.Standard, out _))
        {
            return [];
        }

        // Stored in the one spelling every list uses. CosemObjectList has already refused a code that does not read.
        return
        [
            .. standards.ObjectsOf(profile.Standard, model.Kind).Objects
                .Select(item => FirmwareObjectListRules.RowOf(item.ClassId, item.Obis, item.Version).Value),
        ];
    }
}
