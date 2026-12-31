using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Promote;

/// <summary>
/// Replaces the whole list of a firmware version with the objects a device's meter listed, and names the device as its source.
/// Refused unless that firmware is the one the device expects and <see cref="PromoteRule"/> blocks nothing. A version without a
/// list takes <c>CreateFirmwareObjectListCommand</c> with the device instead. Requires
/// <c>permission.dc.firmware-object-lists.update</c>, <c>permission.dc.devices.read</c> on the device's scope, and the version of
/// the list the page holds.
/// </summary>
/// <remarks>A transition with its extra property <c>NotShown</c>: hidden in the generated views, sent by the COSEM page.</remarks>
/// <param name="Id">DeviceManagement's id of the firmware version, which is the list's id.</param>
/// <param name="DeviceProfileId">The device profile whose objects to take.</param>
public sealed record PromoteCosemObjectListCommand(FirmwareVersionReference Id, DeviceProfileId DeviceProfileId)
    : ICommand<PromoteCosemObjectListCommandResponse>, ITransitionCommand<FirmwareObjectList, FirmwareVersionReference>;
