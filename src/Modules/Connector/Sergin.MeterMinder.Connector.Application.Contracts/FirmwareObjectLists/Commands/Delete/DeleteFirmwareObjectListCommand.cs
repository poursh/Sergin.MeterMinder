using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.Delete;

/// <summary>Deletes the list: the version then has none, and its devices have no firmware list to compare with. Requires <c>permission.cn.firmware-object-lists.update</c>, and the version the page holds.</summary>
public sealed record DeleteFirmwareObjectListCommand(FirmwareVersionReference Id)
    : ICommand<DeleteFirmwareObjectListCommandResponse>, IDeleteCommand<FirmwareObjectList, FirmwareVersionReference>;
