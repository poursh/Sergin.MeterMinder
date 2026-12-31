using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ReadFirmware;
using Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Application.Times;
using Sergin.SharedKernel.Domain.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.ReadFirmware;

/// <summary>
/// Sends a Get of the profile's standard's firmware object through the COSEM request path and waits for the Connector
/// (<see cref="CosemRequestRunner"/>). On success the answer is parsed and recorded on the profile in one save, the way the
/// listener records it on every connection: the read time moves, an event follows only for a new or changed text. A retried run
/// item waits for the request its first attempt queued and records the same answer again, which changes nothing but the time.
/// </summary>
internal sealed class ReadDeviceFirmwareCommandHandler(
    CosemRequestRunner runner,
    ICosemRequestStore requests,
    IRunItemContext runItem,
    IDeviceProfileRepository profiles,
    IDeviceModelProfileRepository modelProfiles,
    DeviceStandardRegistry standards,
    IDeviceCommunicationUnitOfWork unitOfWork,
    IDateTimeProvider clock) : ICommandHandler<ReadDeviceFirmwareCommand>
{
    private const ushort DataClassId = 1;
    private const byte ValueIndex = 2;

    public async Task<ErrorOr<Success>> Handle(ReadDeviceFirmwareCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        DeviceProfile? profile = await profiles.GetAsync(request.Id, cancellationToken);
        if (profile is null)
        {
            return CosemRequestRunner.Failure(CosemErrorCodes.ProfileNotReady, DeviceProfileTexts.ProfileNotReady);
        }

        DeviceModelProfile? model = profile.DeviceModelId is { } modelId
            ? await modelProfiles.GetByModelAsync(modelId, cancellationToken)
            : null;
        string obis = standards.GetOrGeneric(model?.Standard).FirmwareObis;

        ErrorOr<Success> ran = await runner.RunAsync(
            request.Id,
            _ => new CosemTarget(CosemOperation.Get, DataClassId, obis, ValueIndex, CatalogEntry: null, ValueXml: null),
            cancellationToken);
        if (ran.IsError)
        {
            return ran;
        }

        // The runner finished with a succeeded row for this run item; its bare data element is the answer.
        Guid itemId = runItem.RunItemId ?? throw new InvalidOperationException("A COSEM request runs only as a task run item.");
        string? answer = (await requests.FindByRunItemAsync(itemId, cancellationToken))?.ResultXml;
        ErrorOr<string> text = TextOf(answer);
        if (text.IsError)
        {
            return Error.Failure(
                CosemErrorCodes.RequestFailed,
                text.FirstError.Description,
                ErrorText.Of(
                    DeviceProfileTexts.RequestFailed.Detail.Key.Value,
                    new Dictionary<string, object?>(StringComparer.Ordinal) { ["Error"] = text.FirstError.Description }));
        }

        // The profile is the instance loaded before the wait (the validator, the runner and this handler share one tracked copy),
        // so its row_version is that of before it. The meter is connected for the whole wait, which is when the listener records
        // its own reads on this row and DeviceManagement's events write it: a write meanwhile makes this save conflict. That is
        // Unexpected, so the engine runs the item again with a fresh load; the retry finds the finished request and records the
        // same answer (ReportFirmware changes nothing but the time).
        profile.ReportFirmware(text.Value, clock.UtcNow);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return Error.Unexpected("Cosem.Firmware.ChangedMeanwhile", "The device profile changed while the meter was read.");
        }

        return Result.Success;
    }

    private static ErrorOr<string> TextOf(string? answer)
    {
        if (string.IsNullOrWhiteSpace(answer))
        {
            return Error.Validation("Cosem.Firmware.NoAnswer", "The meter answered no value.");
        }

        ErrorOr<System.Xml.Linq.XElement> data = CosemData.ParseSingle(answer);
        if (data.IsError)
        {
            return data.Errors;
        }

        return CosemData.AsciiText(data.Value.Name.LocalName, data.Value.Attribute("Value")?.Value ?? string.Empty);
    }
}
