using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Commands.Types;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetHeader;

/// <summary>What the firmware page shows above its list, found by the version's id. Not found for a missing or removed copy. Requires <c>permission.dc.device-model-profiles.read</c>.</summary>
/// <param name="FirmwareVersionId">DeviceManagement's id of the version.</param>
public sealed record GetFirmwareObjectListHeaderQueryCommand(Guid FirmwareVersionId)
    : IQuery<FirmwareObjectListHeader>, ICollectionTarget<FirmwareObjectList>;
