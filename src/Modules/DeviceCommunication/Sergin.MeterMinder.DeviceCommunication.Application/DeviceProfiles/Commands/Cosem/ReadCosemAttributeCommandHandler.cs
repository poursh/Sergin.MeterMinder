using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>Sends a Get of the named attribute, with no catalog entry and no value, and waits for the Connector (<see cref="CosemRequestRunner"/>).</summary>
internal sealed class ReadCosemAttributeCommandHandler(CosemRequestRunner runner) : ICommandHandler<ReadCosemAttributeCommand>
{
    public Task<ErrorOr<Success>> Handle(ReadCosemAttributeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return runner.RunAsync(
            request.Id,
            _ => Target(request),
            cancellationToken);
    }

    // The validator ran first, so a selection is one valid pair. Task commands round-trip through JSON, which can lose the Kind:
    // a Local bound is converted, any other is UTC whatever it says. A meter selection has the gateway's own times, which are sent as given.
    private static CosemTarget Target(ReadCosemAttributeCommand request)
    {
        if (request.MeterSelection is { } meter)
        {
            (byte byMeter, string meterXml) = CosemAccessSelection.Build(meter);

            return new CosemTarget(
                CosemOperation.Get, request.ClassId, request.Obis, request.Index, CatalogEntry: null, ValueXml: null, byMeter, meterXml);
        }

        if (request.Selection is not { } selection)
        {
            return new CosemTarget(CosemOperation.Get, request.ClassId, request.Obis, request.Index, CatalogEntry: null, ValueXml: null);
        }

        (byte selector, string parametersXml) = CosemAccessSelection.Build(selection with
        {
            FromUtc = selection.FromUtc is { } from ? ToUtc(from) : null,
            ToUtc = selection.ToUtc is { } to ? ToUtc(to) : null,
        });

        return new CosemTarget(
            CosemOperation.Get, request.ClassId, request.Obis, request.Index, CatalogEntry: null, ValueXml: null, selector, parametersXml);
    }

    private static DateTime ToUtc(DateTime value) =>
        value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
