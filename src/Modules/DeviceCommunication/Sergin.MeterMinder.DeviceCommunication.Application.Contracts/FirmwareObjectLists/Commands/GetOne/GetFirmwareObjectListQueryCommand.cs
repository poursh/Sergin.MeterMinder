using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetOne;

/// <summary>A version's object list, versioned with the list's version. Not found when it has no list or its firmware copy is removed. Requires <c>permission.dc.device-model-profiles.read</c>.</summary>
public sealed record GetFirmwareObjectListQueryCommand(FirmwareVersionReference Id)
    : IQuery<FirmwareObjectListResponse>, IGetOneQuery<FirmwareObjectList, FirmwareVersionReference>;
