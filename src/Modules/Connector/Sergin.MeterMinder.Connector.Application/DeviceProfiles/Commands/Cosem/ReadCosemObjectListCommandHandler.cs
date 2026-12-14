using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Cosem;

/// <summary>Sends a Get of the association object_list and waits for the Connector (<see cref="CosemRequestRunner"/>).</summary>
internal sealed class ReadCosemObjectListCommandHandler(CosemRequestRunner runner) : ICommandHandler<ReadCosemObjectListCommand>
{
    public Task<ErrorOr<Success>> Handle(ReadCosemObjectListCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return runner.RunAsync(
            request.Id,
            _ => new CosemTarget(CosemOperation.Get, 15, "0-0:40.0.0.255", 2, CatalogEntry: null, ValueXml: null),
            cancellationToken);
    }
}
