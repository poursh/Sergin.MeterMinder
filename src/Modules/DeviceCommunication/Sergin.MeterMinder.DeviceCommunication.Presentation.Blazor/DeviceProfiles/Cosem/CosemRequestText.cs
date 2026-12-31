using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Application.Localizations.Common;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// How a request is named on the page (its catalog entry's label, or for a free-form request its operation, object and
/// index) and how its failure reads: the meter's result through <see cref="CosemUiTexts.ResultCodeText"/>, an expired request
/// as not connected (the meter or its gateway), the stored texts the task and the Connector write as their declared texts, and a run item that ended without a request
/// through the code it failed with.
/// </summary>
internal static class CosemRequestText
{
    private static readonly Dictionary<string, ErrorTextPair> byErrorCode = new(StringComparer.Ordinal)
    {
        [CosemErrorCodes.RequestInProgress] = DeviceProfileTexts.RequestInProgress,
        [CosemErrorCodes.UnknownEntry] = DeviceProfileTexts.UnknownEntry,
        [CosemErrorCodes.WrongOperation] = DeviceProfileTexts.WrongOperation,
        [CosemErrorCodes.ProfileNotReady] = DeviceProfileTexts.ProfileNotReady,
        [CosemErrorCodes.NotConnected] = DeviceProfileTexts.NotConnected,
        [CosemErrorCodes.GatewayNotConnected] = DeviceProfileTexts.GatewayNotConnected,
        [CosemErrorCodes.ConnectorSilent] = DeviceProfileTexts.ConnectorSilent,
        [CosemErrorCodes.RunItemNotFound] = DeviceProfileTexts.RunItemNotFound,
    };

    // The Connector's reasons not to send a request, or not to take an answer for its own. It stores their English defaults.
    private static readonly TextDefinition[] connectorReasons =
    [
        DeviceProfileTexts.GatewayLinkChanged,
        DeviceProfileTexts.MeterNotReady,
        DeviceProfileTexts.GatewayUnknown,
        DeviceProfileTexts.AnswerToEarlierRequest,
        DeviceProfileTexts.AnswerUnreadable,
        DeviceProfileTexts.MeterTimedOut,
        DeviceProfileTexts.ConnectionLost,
        DeviceProfileTexts.RequestNotSent,
        DeviceProfileTexts.CosemRequestTooLarge,
        DeviceProfileTexts.CosemSecretUnreadable,
    ];

    /// <summary>The meter's refusal, its result translated; null when the request carries no result.</summary>
    public static string? Refusal(IStringLocalizer localizer, CosemRequestItem item)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(item);

        if (item.ResultCode is not { } code)
        {
            return null;
        }

        string result = CosemUiTexts.ResultCodeText(code) is { } text
            ? localizer.Text(text)
            : localizer.Text(CosemUiTexts.ResultUnknown, new { ResultCode = code });

        return localizer.Text(CosemUiTexts.MeterAnswered, new { ResultCode = result });
    }

    /// <summary>
    /// Why the request did not finish, translated: an expired request was not connected, the meter or its gateway; the
    /// texts the task and the Connector store (their English defaults) read as their declared texts; any other stored text (what an exception said) is shown within
    /// "The request failed". Null when the request has no failure to tell.
    /// </summary>
    public static string? Failure(IStringLocalizer localizer, CosemRequestItem item)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(item);

        if (item.Status == CosemRequestStatus.Expired)
        {
            return localizer.Text(item.Error == DeviceProfileTexts.GatewayNotConnected.Detail.Default
                ? DeviceProfileTexts.GatewayNotConnected.Detail
                : DeviceProfileTexts.NotConnected.Detail);
        }

        if (item.Error is not { } error)
        {
            return null;
        }

        TextDefinition? stored = byErrorCode.Values.Select(pair => pair.Detail).Concat(connectorReasons)
            .FirstOrDefault(text => text.Default == error);

        return stored is not null
            ? localizer.Text(stored)
            : localizer.Text(DeviceProfileTexts.RequestFailed.Detail, new { Error = error });
    }

    /// <summary>
    /// Why a run item ended without the request it was to queue, translated from the code it failed with: the COSEM codes
    /// and any other declared code by their texts, else the item's own description.
    /// </summary>
    public static string RunItemFailure(IStringLocalizer localizer, string? errorCode, string? errorDescription)
    {
        ArgumentNullException.ThrowIfNull(localizer);

        if (errorCode is not null)
        {
            if (byErrorCode.TryGetValue(errorCode, out ErrorTextPair? cosem))
            {
                return localizer.Text(cosem.Detail);
            }

            if (ErrorTexts.Declared(errorCode) is { } declared)
            {
                return localizer.Text(declared.Detail);
            }
        }

        return errorDescription is { Length: > 0 } description
            ? description
            : localizer.Text(ErrorTexts.Failure.Detail);
    }

    /// <summary>
    /// What the result dialog shows for a request: its value formatted by its shape or its data type; without a result, why it has none
    /// (the meter's refusal and the failure) or that it has no result.
    /// </summary>
    public static CosemValueView ResultView(IStringLocalizer localizer, CosemRequestItem item, CosemNames? names = null)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(item);

        if (item.ResultXml is { } xml)
        {
            CosemShape? shape = item.Operation == CosemOperation.Get ? names?.ShapeOf(item.ClassId, item.Obis, item.Index) : null;

            return CosemValueFormatter.Format(item.ClassId, item.Index, xml, localizer, shape, names);
        }

        return new CosemValueView(Reason(localizer, item) ?? localizer.Text(CosemUiTexts.NoResult), null, string.Empty);
    }

    /// <summary>Why the request has no result, translated: the meter's refusal and the failure; null when it has neither.</summary>
    public static string? Reason(IStringLocalizer localizer, CosemRequestItem item)
    {
        string[] reasons = [.. new[] { Refusal(localizer, item), Failure(localizer, item) }.OfType<string>()];

        return reasons.Length > 0 ? string.Join(' ', reasons) : null;
    }

    /// <summary>The request's name, followed by the part of the buffer it read when it carried a selection.</summary>
    public static string Label(IStringLocalizer localizer, CosemRequestItem item, ICultureFormatter formatter, TimeZoneInfo timeZone, CosemNames? names = null)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(formatter);
        ArgumentNullException.ThrowIfNull(timeZone);

        string name = item.CatalogEntry is { } key && (names ?? CosemNames.BuiltIn).EntryLabel(key) is { } label
            ? localizer.Text(label)
            : FreeForm(localizer, item.Operation, item.ClassId, item.Obis, item.Index);

        if (item.MeterSelection is { } meter)
        {
            return $"{name} {localizer.Text(CosemUiTexts.HistoryByMeter, new { Meter = meter.MeterNumber, From = OwnTime(meter.From, formatter), To = OwnTime(meter.To, formatter) })}";
        }

        return item.Selection is { } selection ? $"{name} {Selection(localizer, selection, formatter, timeZone)}" : name;
    }

    private static string Selection(IStringLocalizer localizer, CosemSelection selection, ICultureFormatter formatter, TimeZoneInfo timeZone) =>
        selection.IsRange
            ? localizer.Text(CosemUiTexts.HistoryByDate, new { From = Local(selection.FromUtc!.Value, formatter, timeZone), To = Local(selection.ToUtc!.Value, formatter, timeZone) })
            : localizer.Text(CosemUiTexts.HistoryRows, new { From = selection.FromEntry, To = selection.ToEntry });

    // A gateway's own time, shown as it was typed.
    private static string OwnTime(DateTime time, ICultureFormatter formatter) => formatter.DateTime(new DateTimeOffset(time, TimeSpan.Zero), TimeZoneInfo.Utc);

    private static string Local(DateTime utc, ICultureFormatter formatter, TimeZoneInfo timeZone) =>
        formatter.DateTime(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), timeZone);

    public static string FreeForm(IStringLocalizer localizer, CosemOperation operation, int classId, string obis, int index)
    {
        ArgumentNullException.ThrowIfNull(localizer);

        return localizer.Text(CosemUiTexts.FreeFormLabel, new
        {
            Operation = localizer.Text(DeviceProfileTexts.OperationValues.For(operation)),
            Obis = obis,
            ClassId = classId,
            Index = index,
        });
    }
}
