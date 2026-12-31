using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>Sends the catalog entry's Get, with no value, and waits for the Connector (<see cref="CosemRequestRunner"/>).</summary>
internal sealed class ReadCosemObjectCommandHandler(CosemRequestRunner runner) : ICommandHandler<ReadCosemObjectCommand>
{
    public Task<ErrorOr<Success>> Handle(ReadCosemObjectCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return runner.RunAsync(request.Id, catalog => Target(catalog, request.CatalogEntry), cancellationToken);
    }

    private static ErrorOr<CosemTarget> Target(CosemCatalog catalog, string key) => catalog.Find(key) switch
    {
        null => CosemRequestRunner.Failure(CosemErrorCodes.UnknownEntry, DeviceProfileTexts.UnknownEntry),
        { Operation: not CosemOperation.Get } => CosemRequestRunner.Failure(CosemErrorCodes.WrongOperation, DeviceProfileTexts.WrongOperation),
        var entry => new CosemTarget(entry.Operation, entry.ClassId, entry.Obis, entry.Index, entry.Key, ValueXml: null),
    };
}
