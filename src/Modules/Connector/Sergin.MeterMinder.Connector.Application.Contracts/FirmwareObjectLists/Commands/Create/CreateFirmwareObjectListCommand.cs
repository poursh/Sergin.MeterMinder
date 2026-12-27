using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.Create;

/// <summary>
/// Opens the object list of a firmware version. With no device it is an empty <see cref="FirmwareObjectListSource.Manual"/>
/// list to fill by hand; from the standard it is a manual list holding every object the model's device standard lists, for a
/// person to take out what the firmware lacks; with a device it takes the objects that device's meter listed, refused for the same reasons as
/// <c>PromoteCosemObjectListCommand</c>. Refused when the version already has a list or is not a live copy. Requires
/// <c>permission.cn.firmware-object-lists.update</c>, and with a device <c>permission.cn.devices.read</c> on its scope.
/// </summary>
/// <param name="FirmwareVersionId">DeviceManagement's id of the version, which is the list's id.</param>
/// <param name="DeviceProfileId">The device profile whose list to take; null for an empty list, or one from the standard.</param>
/// <param name="FromStandard">True to start from the objects the model's device standard lists; not together with a device.</param>
public sealed record CreateFirmwareObjectListCommand(
    FirmwareVersionReference FirmwareVersionId, DeviceProfileId? DeviceProfileId, bool FromStandard = false)
    : ICommand<CreateFirmwareObjectListCommandResponse>, ICreateCommand<FirmwareObjectList, FirmwareVersionReference>;
