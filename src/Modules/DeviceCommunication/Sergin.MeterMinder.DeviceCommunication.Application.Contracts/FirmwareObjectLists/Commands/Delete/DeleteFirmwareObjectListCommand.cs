using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Delete;

/// <summary>Deletes the list: the version then has none, and its devices have no firmware list to compare with. Requires <c>permission.dc.firmware-object-lists.update</c>, and the version the page holds.</summary>
public sealed record DeleteFirmwareObjectListCommand(FirmwareVersionReference Id)
    : ICommand<DeleteFirmwareObjectListCommandResponse>, IDeleteCommand<FirmwareObjectList, FirmwareVersionReference>;
