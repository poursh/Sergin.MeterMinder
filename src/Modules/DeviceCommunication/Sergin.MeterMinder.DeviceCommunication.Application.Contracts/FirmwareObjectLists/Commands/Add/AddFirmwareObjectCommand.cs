using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Add;

/// <summary>Adds an object to the list, and makes it manual. Refused when the list already holds the object (class id and OBIS code) in any version. Requires <c>permission.dc.firmware-object-lists.update</c>, and the version the page holds.</summary>
/// <remarks>A transition with its extra properties <c>NotShown</c>: hidden in the generated views, sent by the firmware page.</remarks>
public sealed record AddFirmwareObjectCommand(FirmwareVersionReference Id, int ClassId, string Obis, int Version)
    : ICommand<AddFirmwareObjectCommandResponse>, ITransitionCommand<FirmwareObjectList, FirmwareVersionReference>;
