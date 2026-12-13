using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.CosemRequests;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// The texts only the COSEM commands page shows: its title and parts, each catalog entry's label and confirmation (keyed by
/// the entry's key, see <see cref="EntryLabel"/>), the request statuses and the formatted results. The fields of the free-form
/// request are <see cref="DeviceProfileTexts"/>'.
/// </summary>
public static class CosemUiTexts
{
    private static readonly TextCategory category = DeviceProfileTexts.Category.Child("Cosem");

    private static readonly TextCategory entries = category.Child("Entries");

    private static readonly TextCategory confirms = category.Child("Confirms");

    private static readonly TextCategory statuses = category.Child("Statuses");

    private static readonly TextCategory results = category.Child("Results");

    public static readonly TextDefinition Title = category.Text("Title", "COSEM commands");

    public static readonly TextDefinition Guided = category.Text("Guided", "Guided");

    public static readonly TextDefinition FreeForm = category.Text("FreeForm", "Free-form");

    public static readonly TextDefinition Request = category.Text("Request", "Request");

    public static readonly TextDefinition Send = category.Text("Send", "Send");

    public static readonly TextDefinition SendTitle = category.Text("SendTitle", "Send to the meter");

    public static readonly TextDefinition NoProfile = category.Text("NoProfile", "This device has no Connector profile.");

    public static readonly TextDefinition NoGuided = category.Text("NoGuided", "No guided commands for this device standard.");

    public static readonly TextDefinition NotReady = category.Text(
        "NotReady", "The device profile is Pending, so no request can be sent until it is Ready.");

    public static readonly TextDefinition ClockDateTime = category.Text("ClockDateTime", "Meter date and time");

    public static readonly TextDefinition ClockDateTimeHint = category.Text(
        "ClockDateTimeHint", "The meter's local time, as yyyy-MM-dd HH:mm:ss.");

    public static readonly TextDefinition ClockDateTimeFormat = category.Text(
        "ClockDateTimeFormat", "Enter the date and time as yyyy-MM-dd HH:mm:ss.");

    public static readonly TextDefinition Deviation = category.Text("Deviation", "Deviation (minutes)");

    public static readonly TextDefinition DeviationNotSpecified = category.Text("DeviationNotSpecified", "Deviation not specified");

    /// <summary>The deviation shown as a UTC offset beside its field: UTC = local + deviation, so −210 is UTC+03:30.</summary>
    public static readonly TextDefinition DeviationOffset = category.Text(
        "DeviationOffset", "deviation {Deviation} = UTC{Offset}", "{Offset} is a sign and hh:mm, such as +03:30.");

    public static readonly TextDefinition CurrentRequest = category.Text("CurrentRequest", "Current request");

    public static readonly TextDefinition NoRequest = category.Text("NoRequest", "No request has been sent to this device yet.");

    public static readonly TextDefinition Queued = category.Text("Queued", "Queued");

    public static readonly TextDefinition Sent = category.Text("Sent", "sent {Time}");

    public static readonly TextDefinition Took = category.Text("Took", "{Seconds} s", "How long the meter took to answer.");

    public static readonly TextDefinition MeterAnswered = category.Text("MeterAnswered", "The meter answered {ResultCode}.");

    public static readonly TextDefinition RawResponse = category.Text("RawResponse", "Raw response");

    public static readonly TextDefinition History = category.Text("History", "History");

    public static readonly TextDefinition NoHistory = category.Text("NoHistory", "No requests yet.");

    public static readonly TextDefinition SentAt = category.Text("SentAt", "Sent");

    public static readonly TextDefinition Status = category.Text("Status", "Status");

    public static readonly TextDefinition RequestedBy = category.Text("RequestedBy", "Sent by");

    /// <summary>A free-form request's name: its operation, object and index.</summary>
    public static readonly TextDefinition FreeFormLabel = category.Text(
        "FreeFormLabel", "{Operation} {Obis}, class {ClassId}, index {Index}");

    public static readonly TextDefinition FreeFormConfirm = category.Text(
        "FreeFormConfirm", "Send {Request} to the meter? The meter carries it out at once.");

    public static readonly TextDefinition StatusPending = statuses.Text("Pending", "Waiting for the Connector");

    public static readonly TextDefinition StatusClaimed = statuses.Text("Claimed", "Sending");

    public static readonly TextDefinition StatusSucceeded = statuses.Text("Succeeded", "Succeeded");

    public static readonly TextDefinition StatusFailed = statuses.Text("Failed", "Failed");

    public static readonly TextDefinition StatusExpired = statuses.Text("Expired", "Expired");

    public static readonly TextDefinition StatusCancelled = statuses.Text("Cancelled", "Cancelled");

    public static readonly TextDefinition Connected = results.Text("Connected", "Connected");

    public static readonly TextDefinition Disconnected = results.Text("Disconnected", "Disconnected");

    public static readonly TextDefinition ReadyForReconnection = results.Text("ReadyForReconnection", "Ready for reconnection");

    public static readonly TextDefinition Clock = results.Text(
        "Clock", "{Time}, deviation {Deviation}, status {Status}", "A clock the meter reported; {Status} is the clock status byte.");

    public static readonly TextDefinition ClockNotSpecified = results.Text(
        "ClockNotSpecified", "{Time}, deviation not specified, status {Status}");

    public static readonly TextDefinition ClockUtc = results.Text("ClockUtc", "{Clock} (UTC {Utc})");

    public static readonly TextDefinition ClockGet = entries.Text("ClockTimeGet", "Clock — read time");

    public static readonly TextDefinition ClockSetNow = entries.Text("ClockTimeSetNow", "Clock — set to HES time");

    public static readonly TextDefinition ClockSet = entries.Text("ClockTimeSet", "Clock — set to a value");

    public static readonly TextDefinition OutputStateGet = entries.Text("DisconnectOutputStateGet", "Disconnect control — read output state");

    public static readonly TextDefinition ControlStateGet = entries.Text("DisconnectControlStateGet", "Disconnect control — read control state");

    public static readonly TextDefinition RemoteDisconnect = entries.Text("DisconnectRemoteDisconnect", "Disconnect control — disconnect");

    public static readonly TextDefinition RemoteReconnect = entries.Text("DisconnectRemoteReconnect", "Disconnect control — reconnect");

    public static readonly TextDefinition ConfirmClockSetNow = confirms.Text(
        "ClockTimeSetNow", "Set the meter's clock to the HES time (UTC, deviation 0)?");

    public static readonly TextDefinition ConfirmClockSet = confirms.Text(
        "ClockTimeSet", "Set the meter's clock to {Value}?");

    public static readonly TextDefinition ConfirmRemoteDisconnect = confirms.Text(
        "DisconnectRemoteDisconnect", "Disconnect the supply at this meter? The customer loses power.");

    public static readonly TextDefinition ConfirmRemoteReconnect = confirms.Text(
        "DisconnectRemoteReconnect", "Reconnect the supply at this meter?");

    private static readonly Dictionary<string, (TextDefinition Label, TextDefinition? Confirm)> byKey = new(StringComparer.Ordinal)
    {
        ["clock.time.get"] = (ClockGet, null),
        ["clock.time.set-now"] = (ClockSetNow, ConfirmClockSetNow),
        ["clock.time.set"] = (ClockSet, ConfirmClockSet),
        ["disconnect.output-state.get"] = (OutputStateGet, null),
        ["disconnect.control-state.get"] = (ControlStateGet, null),
        ["disconnect.remote-disconnect"] = (RemoteDisconnect, ConfirmRemoteDisconnect),
        ["disconnect.remote-reconnect"] = (RemoteReconnect, ConfirmRemoteReconnect),
    };

    /// <summary>The label of the catalog entry <paramref name="key"/>, or null for a key no catalog declares.</summary>
    public static TextDefinition? EntryLabel(string key) => byKey.TryGetValue(key, out (TextDefinition Label, TextDefinition? Confirm) texts) ? texts.Label : null;

    /// <summary>What the person confirms before entry <paramref name="key"/> is sent, or null when it has no text of its own.</summary>
    public static TextDefinition? EntryConfirm(string key) => byKey.TryGetValue(key, out (TextDefinition Label, TextDefinition? Confirm) texts) ? texts.Confirm : null;

    /// <summary>The name of a request status.</summary>
    public static TextDefinition StatusText(CosemRequestStatus status) => status switch
    {
        CosemRequestStatus.Pending => StatusPending,
        CosemRequestStatus.Claimed => StatusClaimed,
        CosemRequestStatus.Succeeded => StatusSucceeded,
        CosemRequestStatus.Failed => StatusFailed,
        CosemRequestStatus.Expired => StatusExpired,
        _ => StatusCancelled,
    };
}
