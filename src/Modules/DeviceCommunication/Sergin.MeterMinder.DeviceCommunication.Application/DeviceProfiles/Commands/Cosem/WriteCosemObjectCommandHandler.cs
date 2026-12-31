using System.Text.Json;
using System.Text.Json.Nodes;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Domain.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

/// <summary>
/// Sends the catalog entry's Set or Action with the value its kind names, and waits for the Connector
/// (<see cref="CosemRequestRunner"/>): an entered clock value as a COSEM date-time octet string (clock status 0, day of week
/// from the date), the HES time as a marker the Connector replaces with its UTC time when it sends, <c>integer 0</c>, or an entered value written by the entry's shape.
/// </summary>
internal sealed class WriteCosemObjectCommandHandler(CosemRequestRunner runner, ICosemValueProtector protector) : ICommandHandler<WriteCosemObjectCommand>
{
    private static readonly JsonDocumentOptions strict = new() { AllowDuplicateProperties = false };

    public Task<ErrorOr<Success>> Handle(WriteCosemObjectCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return runner.RunAsync(request.Id, catalog => Target(catalog, request), cancellationToken);
    }

    private ErrorOr<CosemTarget> Target(CosemCatalog catalog, WriteCosemObjectCommand request)
    {
        CosemCatalogEntry? entry = catalog.Find(request.CatalogEntry);

        if (entry is null)
        {
            return CosemRequestRunner.Failure(CosemErrorCodes.UnknownEntry, DeviceProfileTexts.UnknownEntry);
        }

        if (entry.Operation is not (CosemOperation.Set or CosemOperation.Action))
        {
            return CosemRequestRunner.Failure(CosemErrorCodes.WrongOperation, DeviceProfileTexts.WrongOperation);
        }

        if (entry is { ValueKind: CosemValueKind.Shaped, Shape: { } shape })
        {
            // Protected again for the request row: the Connector opens it when it sends.
            bool secret = CosemShapeSecrets.Has(shape);
            string? entered = secret && request.Value is not null ? protector.Unprotect(request.Value) : request.Value;
            ErrorOr<string> written = ShapedXml(shape, entered);

            if (written.IsError)
            {
                return Error.Validation(
                    nameof(WriteCosemObjectCommand.Value),
                    DeviceProfileTexts.CosemValueShape.Default,
                    ErrorText.Of(DeviceProfileTexts.CosemValueShape.Key.Value));
            }

            return new CosemTarget(entry.Operation, entry.ClassId, entry.Obis, entry.Index, entry.Key, secret ? protector.Protect(written.Value) : written.Value, ValueIsProtected: secret);
        }

        string? value = entry.ValueKind switch
        {
            CosemValueKind.ClockValue when request.Clock is { } clock =>
                CosemData.OctetString(new CosemDateTime(clock.DateTime, clock.DeviationMinutes, clock.DeviationMinutes is null ? (byte)0xFF : (byte)0x00).ToBytes()),
            CosemValueKind.ClockValue => null,
            CosemValueKind.HesTimeNow => CosemRequestRunner.HesTimeNowMarker,
            CosemValueKind.ActionZero => CosemData.Integer(0),
            CosemValueKind.TypedValue => request.Value is null ? null : TypedXml(entry, request.Value),
            _ => null,
        };

        if (entry.ValueKind == CosemValueKind.ClockValue && value is null)
        {
            return Error.Validation(
                nameof(WriteCosemObjectCommand.Clock),
                DeviceProfileTexts.CosemClockRequired.Default,
                ErrorText.Of(DeviceProfileTexts.CosemClockRequired.Key.Value));
        }

        if (entry.ValueKind == CosemValueKind.TypedValue)
        {
            if (string.IsNullOrWhiteSpace(request.Value))
            {
                return Error.Validation(
                    nameof(WriteCosemObjectCommand.Value),
                    DeviceProfileTexts.CosemValueRequired.Default,
                    ErrorText.Of(DeviceProfileTexts.CosemValueRequired.Key.Value));
            }

            if (value is null)
            {
                return Error.Validation(
                    nameof(WriteCosemObjectCommand.Value),
                    DeviceProfileTexts.CosemValueFormat.Default.Replace("{DataType}", DataTypeOf(entry) ?? string.Empty, StringComparison.Ordinal),
                    ErrorText.Of(DeviceProfileTexts.CosemValueFormat.Key.Value));
            }
        }

        return new CosemTarget(entry.Operation, entry.ClassId, entry.Obis, entry.Index, entry.Key, value);
    }

    // The attribute's data type comes from the interface class table; the validator has already proved the text converts.
    private static string? TypedXml(CosemCatalogEntry entry, string? text)
    {
        string? dataType = DataTypeOf(entry);
        if (dataType is null || text is null)
        {
            return null;
        }

        ErrorOr<string> xml = CosemTypedValue.ToXml(dataType, text);
        return xml.IsError ? null : xml.Value;
    }

    /// <summary>The data element for the JSON <paramref name="value"/>. The code of an error is the path of what is wrong.</summary>
    internal static ErrorOr<string> ShapedXml(CosemShape shape, string? value)
    {
        try
        {
            JsonNode? entered = string.IsNullOrWhiteSpace(value) ? null : JsonNode.Parse(value, documentOptions: strict);

            return CosemShapeWriter.ToXml(shape, entered);
        }
        catch (JsonException)
        {
            return Error.Validation(CosemShapeWriter.RootPath, "The value is not JSON.");
        }
    }

    internal static string? DataTypeOf(CosemCatalogEntry entry)
        => CosemInterfaceClasses.Find(entry.ClassId)?.Attributes.FirstOrDefault(a => a.Index == entry.Index)?.DataType;
}
