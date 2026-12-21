using Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Commands.Types;

namespace Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.GetHeader;

/// <summary>What the firmware page shows above its list, found by the version's id. Not found for a missing or removed copy. Requires <c>permission.cn.device-model-profiles.read</c>.</summary>
/// <param name="FirmwareVersionId">DeviceManagement's id of the version.</param>
public sealed record GetFirmwareObjectListHeaderQueryCommand(Guid FirmwareVersionId)
    : IQuery<FirmwareObjectListHeader>, ICollectionTarget<FirmwareObjectList>;
