using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>Sends a Get of the association object_list and waits for the Connector (<see cref="CosemRequestRunner"/>).</summary>
internal sealed class ReadCosemObjectListCommandHandler(CosemRequestRunner runner) : ICommandHandler<ReadCosemObjectListCommand>
{
    public Task<ErrorOr<Success>> Handle(ReadCosemObjectListCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return runner.RunAsync(
            request.Id,
            _ => new CosemTarget(CosemOperation.Get, AssociationObjectList.ClassId, AssociationObjectList.Obis, AssociationObjectList.Index, CatalogEntry: null, ValueXml: null),
            cancellationToken);
    }
}
