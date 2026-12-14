using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.DeviceProfiles.Commands.Cosem;

/// <summary>Sends a Get of the named attribute, with no catalog entry and no value, and waits for the Connector (<see cref="CosemRequestRunner"/>).</summary>
internal sealed class ReadCosemAttributeCommandHandler(CosemRequestRunner runner) : ICommandHandler<ReadCosemAttributeCommand>
{
    public Task<ErrorOr<Success>> Handle(ReadCosemAttributeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return runner.RunAsync(
            request.Id,
            _ => new CosemTarget(CosemOperation.Get, request.ClassId, request.Obis, request.Index, CatalogEntry: null, ValueXml: null),
            cancellationToken);
    }
}
