using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>
/// Sends the free-form request as given, with no catalog (any standard takes it), and waits for the Connector
/// (<see cref="CosemRequestRunner"/>). The OBIS code is stored as entered; the Connector parses it when it sends.
/// </summary>
internal sealed class SendCosemRequestCommandHandler(CosemRequestRunner runner) : ICommandHandler<SendCosemRequestCommand>
{
    public Task<ErrorOr<Success>> Handle(SendCosemRequestCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var target = new CosemTarget(
            request.Operation,
            request.ClassId,
            request.Obis,
            request.Index,
            CatalogEntry: null,
            string.IsNullOrWhiteSpace(request.ValueXml) ? null : request.ValueXml);

        return runner.RunAsync(request.Id, _ => target, cancellationToken);
    }
}
