using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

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

    private static readonly TextCategory resultCodes = category.Child("ResultCodes");

    public static readonly TextDefinition Title = category.Text("Title", "COSEM commands");

    public static readonly TextDefinition FreeForm = category.Text("FreeForm", "Free-form");

    public static readonly TextDefinition Request = category.Text("Request", "Request");

    public static readonly TextDefinition Send = category.Text("Send", "Send");

    public static readonly TextDefinition Get = category.Text("Get", "Get");

    public static readonly TextDefinition Set = category.Text("Set", "Set");

    public static readonly TextDefinition Run = category.Text("Run", "Run");

    public static readonly TextDefinition GetScaled = category.Text("GetScaled", "Get scaled");

    public static readonly TextDefinition SyncToHes = category.Text("SyncToHes", "Sync to HES");

    /// <summary>A profile buffer row's read of the rows captured between two date-times.</summary>
    public static readonly TextDefinition ByDate = category.Text("ByDate", "By date");

    /// <summary>A profile buffer row's read of the newest rows.</summary>
    public static readonly TextDefinition LastRows = category.Text("LastRows", "Last rows");

    /// <summary>The read of one meter's rows from what a gateway stores for its meters.</summary>
    public static readonly TextDefinition ByMeter = category.Text("ByMeter", "By meter and date");

    public static readonly TextDefinition MeterNumber = category.Text("MeterNumber", "Meter number");

    public static readonly TextDefinition MeterNumberFormat = category.Text(
        "MeterNumberFormat", "Enter a meter number of at most 32 Latin letters, digits and signs.");

    public static readonly TextDefinition GatewayTimeHint = category.Text(
        "GatewayTimeHint", "The DCU's own clock time.", "Under From and To of a read by meter: these times are not in the page's time zone.");

    /// <summary>The label of the field that confirms a command which can cut a device off.</summary>
    public static readonly TextDefinition TypeToConfirm = category.Text("TypeToConfirm", "Type {Name} to confirm", "{Name} is the device's own name.");

    public static readonly TextDefinition OnePerLine = category.Text("OnePerLine", "One per line.");

    public static readonly TextDefinition LineInvalid = category.Text("LineInvalid", "Line {Line} is not valid.");

    public static readonly TextDefinition NumberLimits = category.Text("NumberLimits", "A number from {Min} to {Max}.");

    public static readonly TextDefinition TextLimits = category.Text("TextLimits", "{Min} to {Max} characters.");

    public static readonly TextDefinition HexLimits = category.Text("HexLimits", "{Digits} hexadecimal digits.");

    public static readonly TextDefinition UrlLimits = category.Text("UrlLimits", "An address that starts with http:// or https://.");

    public static readonly TextDefinition From = category.Text("From", "From");

    public static readonly TextDefinition To = category.Text("To", "To");

    public static readonly TextDefinition Rows = category.Text("Rows", "Rows");

    public static readonly TextDefinition NoRows = category.Text("NoRows", "The profile has no rows.");

    /// <summary>In place of a value the device does not have (<c>CosemShapeTextKeys.NotSet</c>).</summary>
    public static readonly TextDefinition NotSet = category.Text("NotSet", "not set");

    /// <summary>In place of a secret (<c>CosemShapeTextKeys.Hidden</c>).</summary>
    public static readonly TextDefinition Hidden = category.Text("Hidden", "Hidden");

    /// <summary>The header of a value nobody named (<c>CosemShapeTextKeys.ValueColumn</c>).</summary>
    public static readonly TextDefinition ValueColumn = category.Text("ValueColumn", "Value");

    /// <summary>As <see cref="ValueColumn"/>, where a table has more than one.</summary>
    public static readonly TextDefinition ValueColumnNumbered = category.Text("ValueColumnNumbered", "Value {Number}");

    public static readonly TextDefinition EntriesUnreadable = category.Text("EntriesUnreadable", "The number of rows could not be read.");

    public static readonly TextDefinition SupplyConnected = category.Text("SupplyConnected", "The meter reports that the supply is connected.");

    public static readonly TextDefinition SupplyDisconnected = category.Text("SupplyDisconnected", "The meter reports that the supply is still disconnected.");

    public static readonly TextDefinition SupplyWaitsForButton = category.Text("SupplyWaitsForButton", "The supply is not back yet. The meter waits for a person to push its button.");

    public static readonly TextDefinition RangeOrder = category.Text("RangeOrder", "From must be before To, at most 31 days apart.");

    public static readonly TextDefinition RangeFormat = category.Text(
        "RangeFormat", "Enter the date and time as yyyy-MM-dd HH:mm.", "From and To are in the page's time zone.");

    /// <summary>The object list panel's button: reads the meter's association object_list, which then becomes the tree.</summary>
    public static readonly TextDefinition Discover = category.Text("Discover", "Discover");

    /// <summary>The Discover button's tooltip: what the read does.</summary>
    public static readonly TextDefinition DiscoverHint = category.Text(
        "DiscoverHint", "Read the object list from the meter and show its objects here.");

    /// <summary>The object_list row's extra: the same read as Discover.</summary>
    public static readonly TextDefinition RefreshTree = category.Text("RefreshTree", "Refresh tree");

    public static readonly TextDefinition FromMeter = category.Text(
        "FromMeter", "From the meter, read {ReadAt}", "The tree's caption when it lists the objects the meter reported; {ReadAt} is the time the objects were read, in the viewer time zone.");

    public static readonly TextDefinition StandardList = category.Text(
        "StandardList", "{Standard} standard list", "The tree's caption when no object list was read from the meter; {Standard} is the device standard.");

    /// <summary>The tree's caption when it lists the objects of the firmware the device expects, as no object list was read from the meter.</summary>
    public static readonly TextDefinition FromFirmware = category.Text(
        "FromFirmware", "From firmware {Version} list", "The tree's caption when the meter was never read and the firmware's list is shown; {Version} is the firmware version.");

    /// <summary>The differences panel's title when the meter's objects differ from the firmware's list.</summary>
    public static readonly TextDefinition DiffersTitle = category.Text(
        "DiffersTitle", "Differs from firmware {Version} list", "{Version} is the firmware version the device expects.");

    /// <summary>The differences panel's title when the meter's objects equal the firmware's list.</summary>
    public static readonly TextDefinition MatchesTitle = category.Text(
        "MatchesTitle", "Matches firmware {Version} list", "{Version} is the firmware version the device expects.");

    /// <summary>The differences panel's line when the device's firmware has no list to compare with.</summary>
    public static readonly TextDefinition NoFirmwareList = category.Text("NoFirmwareList", "This device's firmware has no object list.");

    /// <summary>The differences panel's line when the meter's objects were never read.</summary>
    public static readonly TextDefinition DiffNotDiscovered = category.Text("DiffNotDiscovered", "Discover this meter first.");

    public static readonly TextDefinition DiffGroup = category.Text("DiffGroup", "Difference");

    public static readonly TextDefinition DiffClass = category.Text("DiffClass", "Class");

    public static readonly TextDefinition DiffObis = category.Text("DiffObis", "OBIS code");

    public static readonly TextDefinition DiffFirmwareVersion = category.Text("DiffFirmwareVersion", "Firmware version");

    public static readonly TextDefinition DiffDeviceVersion = category.Text("DiffDeviceVersion", "Device version");

    /// <summary>The group of objects the firmware's list holds and the meter did not list.</summary>
    public static readonly TextDefinition GroupMissing = category.Text("GroupMissing", "Missing from the meter");

    /// <summary>The group of objects the meter listed and the firmware's list does not hold.</summary>
    public static readonly TextDefinition GroupExtra = category.Text("GroupExtra", "Not in the firmware list");

    /// <summary>The group of objects both lists hold in different versions.</summary>
    public static readonly TextDefinition GroupOtherVersion = category.Text(
        "GroupOtherVersion", "Other version ({Firmware} → {Device})", "{Firmware} is the interface class version in the firmware's list, {Device} the meter's.");

    /// <summary>The button that makes the meter's objects the firmware's list.</summary>
    public static readonly TextDefinition PromoteButton = category.Text(
        "PromoteButton", "Use as firmware {Version} list", "{Version} is the firmware version the device expects.");

    /// <summary>The same button when the device expects no firmware.</summary>
    public static readonly TextDefinition PromoteButtonUnnamed = category.Text("PromoteButtonUnnamed", "Use as firmware list");

    public static readonly TextDefinition PromoteTitle = category.Text("PromoteTitle", "Firmware object list");

    public static readonly TextDefinition PromoteYes = category.Text("PromoteYes", "Use as list");

    public static readonly TextDefinition PromoteReplaceConfirm = category.Text(
        "PromoteReplaceConfirm",
        "Replaces {Old} objects of firmware {Version} with {New} from {Device} (Discovered {Time}).",
        "{Old} is the object count of the firmware's list now, {New} that of the meter's; {Device} is the device's id and {Time} when its objects were read.");

    public static readonly TextDefinition PromoteCreateConfirm = category.Text(
        "PromoteCreateConfirm",
        "Creates the firmware {Version} list with {New} objects from {Device}.",
        "{New} is the object count of the meter's list; {Device} is the device's id.");

    public static readonly TextDefinition PromoteDone = category.Text("PromoteDone", "The firmware {Version} list was saved.");

    /// <summary>Said when the firmware's list changed (or appeared) after the person confirmed: nothing was replaced.</summary>
    public static readonly TextDefinition PromoteChanged = category.Text(
        "PromoteChanged",
        "The firmware {Version} list was changed by someone else. Nothing was replaced; the page shows its current state.",
        "{Version} is the firmware version.");

    public static readonly TextDefinition PromoteAlreadyMatches = category.Text("PromoteAlreadyMatches", "Already matches the list");

    public static readonly TextDefinition PromoteNoExpected = category.Text("PromoteNoExpected", "No expected firmware");

    public static readonly TextDefinition PromoteNotReported = category.Text("PromoteNotReported", "The meter has not reported its firmware");

    public static readonly TextDefinition PromoteDiffers = category.Text(
        "PromoteDiffers", "Meter reports {Reported}, expects {Expected}", "{Reported} is the firmware the meter reports, {Expected} the one the device expects.");

    public static readonly TextDefinition PromoteNotDiscovered = category.Text("PromoteNotDiscovered", "Discover first");

    public static readonly TextDefinition PromoteUnderOther = category.Text(
        "PromoteUnderOther", "Discovered under {Read}; Discover again", "{Read} is the firmware the meter's objects were read under.");

    public static readonly TextDefinition PromoteUnderUnknown = category.Text(
        "PromoteUnderUnknown", "Discovered before its firmware was read; Discover again");

    /// <summary>An attribute of a class the page does not know: its index only.</summary>
    public static readonly TextDefinition UnnamedAttribute = category.Text("UnnamedAttribute", "attribute {Index}");

    public static readonly TextDefinition UnknownType = category.Text("UnknownType", "unknown type");

    public static readonly TextDefinition RowCount = results.Text("RowCount", "{Count} rows");

    /// <summary>A cell the meter left out of a profile's row, whose value does not follow from the rows before.</summary>
    public static readonly TextDefinition NotSent = results.Text("NotSent", "not sent");

    public static readonly TextDefinition CellsFilled = results.Text(
        "CellsFilled", "{Count} cells the meter left out are filled in from the row before.", "Shown with the rows of a profile.");

    public static readonly TextDefinition TimesNotSent = results.Text(
        "TimesNotSent", "{Count} times the meter left out are not known. Read capture_objects and capture_period of this profile: its newest rows then show them.",
        "Shown with the rows of a profile.");

    public static readonly TextDefinition AccessRightsCount = results.Text(
        "AccessRightsCount", "{Attributes} attributes, {Methods} methods");

    public static readonly TextDefinition ScalerUnit = results.Text(
        "ScalerUnit", "{Scaler}, {Unit}", "A scaler and unit, shown in braces: the scaler is a power of ten.");

    public static readonly TextDefinition HeaderClassId = results.Text("HeaderClassId", "class_id");

    public static readonly TextDefinition HeaderVersion = results.Text("HeaderVersion", "version");

    public static readonly TextDefinition HeaderLogicalName = results.Text("HeaderLogicalName", "logical_name");

    public static readonly TextDefinition HeaderAccessRights = results.Text("HeaderAccessRights", "access_rights");

    public static readonly TextDefinition HeaderAttributeIndex = results.Text("HeaderAttributeIndex", "attribute_index");

    public static readonly TextDefinition HeaderDataIndex = results.Text("HeaderDataIndex", "data_index");

    public static readonly TextDefinition SendTitle = category.Text("SendTitle", "Send to the meter");

    // What the task pages name each COSEM task by. The tasks are hidden in the device profile view, which would otherwise
    // name all three by the aggregate ("Device profile").
    public static readonly TextDefinition ReadTask = category.Text("ReadTask", "Read COSEM object");

    public static readonly TextDefinition ReadAttributeTask = category.Text("ReadAttributeTask", "Read COSEM attribute");

    public static readonly TextDefinition ReadFirmwareTask = category.Text("ReadFirmwareTask", "Read firmware");

    public static readonly TextDefinition DiscoverTask = category.Text("DiscoverTask", "Discover COSEM objects");

    public static readonly TextDefinition WriteTask = category.Text("WriteTask", "Write COSEM object");

    public static readonly TextDefinition SendTask = category.Text("SendTask", "Send COSEM request");

    public static readonly TextDefinition NoProfile =category.Text("NoProfile", "This device has no communication profile.");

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

    public static readonly TextDefinition Sent = category.Text("Sent", "sent {Time}");

    public static readonly TextDefinition MeterAnswered = category.Text(
        "MeterAnswered", "The meter refused: {ResultCode}.", "{ResultCode} is the meter's data-access or action result, translated.");

    /// <summary>The label of the header's connection line, whose value is a <see cref="DevicePresenceSign"/>.</summary>
    public static readonly TextDefinition Connection = category.Text("Connection", "Connection");

    // The DLMS data-access-result and action-result values, by the name the Connector stores (Gurux's ErrorCode names; an
    // action result uses the same names). Blue Book numbers in the descriptions.
    public static readonly TextDefinition ResultHardwareFault = resultCodes.Text("HardwareFault", "hardware fault", "Result 1.");

    public static readonly TextDefinition ResultTemporaryFailure = resultCodes.Text("TemporaryFailure", "temporary failure", "Result 2.");

    public static readonly TextDefinition ResultReadWriteDenied = resultCodes.Text("ReadWriteDenied", "access denied", "Result 3: read-write-denied.");

    public static readonly TextDefinition ResultUndefinedObject = resultCodes.Text("UndefinedObject", "object not defined", "Result 4: object-undefined.");

    public static readonly TextDefinition ResultInconsistentClass = resultCodes.Text(
        "InconsistentClass", "object class inconsistent", "Result 9: object-class-inconsistent.");

    public static readonly TextDefinition ResultUnavailableObject = resultCodes.Text(
        "UnavailableObject", "object unavailable", "Result 11: object-unavailable.");

    public static readonly TextDefinition ResultUnmatchedType = resultCodes.Text("UnmatchedType", "type unmatched", "Result 12: type-unmatched.");

    public static readonly TextDefinition ResultAccessViolated = resultCodes.Text(
        "AccessViolated", "scope of access violated", "Result 13: scope-of-access-violated.");

    public static readonly TextDefinition ResultDataBlockUnavailable = resultCodes.Text(
        "DataBlockUnavailable", "data block unavailable", "Result 14.");

    public static readonly TextDefinition ResultLongGetOrReadAborted = resultCodes.Text(
        "LongGetOrReadAborted", "long transfer aborted", "Result 15: long-get-aborted, or long-action-aborted.");

    public static readonly TextDefinition ResultNoLongGetOrReadInProgress = resultCodes.Text(
        "NoLongGetOrReadInProgress", "no long transfer in progress", "Result 16: no-long-get-in-progress, or no-long-action-in-progress.");

    public static readonly TextDefinition ResultLongSetOrWriteAborted = resultCodes.Text(
        "LongSetOrWriteAborted", "long write aborted", "Result 17: long-set-aborted.");

    public static readonly TextDefinition ResultNoLongSetOrWriteInProgress = resultCodes.Text(
        "NoLongSetOrWriteInProgress", "no long write in progress", "Result 18: no-long-set-in-progress.");

    public static readonly TextDefinition ResultDataBlockNumberInvalid = resultCodes.Text(
        "DataBlockNumberInvalid", "data block number invalid", "Result 19.");

    public static readonly TextDefinition ResultOtherReason = resultCodes.Text("OtherReason", "other reason", "Result 250.");

    /// <summary>A result name no text is declared for: the name as the meter's library gave it.</summary>
    public static readonly TextDefinition ResultUnknown = resultCodes.Text("Unknown", "result {ResultCode}");

    public static readonly TextDefinition History = category.Text("History", "History");

    public static readonly TextDefinition NoHistory = category.Text("NoHistory", "No requests yet.");

    public static readonly TextDefinition SentAt = category.Text("SentAt", "Sent");

    public static readonly TextDefinition Status = category.Text("Status", "Status");

    public static readonly TextDefinition RequestedBy = category.Text("RequestedBy", "Sent by");

    public static readonly TextDefinition FailureReason = category.Text("FailureReason", "Failure reason");

    /// <summary>A free-form request's name: its operation, object and index.</summary>
    public static readonly TextDefinition FreeFormLabel = category.Text(
        "FreeFormLabel", "{Operation} {Obis}, class {ClassId}, index {Index}");

    public static readonly TextDefinition HistoryByMeter = category.Text(
        "HistoryByMeter", "meter {Meter}, {From} – {To}", "A read of one meter's stored rows, after the attribute; {From} and {To} are the gateway's own clock times.");

    public static readonly TextDefinition HistoryByDate = category.Text(
        "HistoryByDate", "by date {From} – {To}", "A profile buffer read by date range, after the attribute; {From} and {To} are dates and times in the viewer time zone.");

    public static readonly TextDefinition HistoryRows = category.Text(
        "HistoryRows", "rows {From}–{To}", "A profile buffer read by entry range, after the attribute; {From} and {To} are entry numbers.");

    public static readonly TextDefinition FreeFormConfirm = category.Text(
        "FreeFormConfirm", "Send {Request} to the meter? The meter carries it out at once.");

    public static readonly TextDefinition StatusPending = statuses.Text("Pending", "Waiting for the Connector");

    public static readonly TextDefinition StatusPendingGateway = statuses.Text("PendingGateway", "Waiting for the gateway");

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

    public static readonly TextDefinition TimeZoneSet = entries.Text("ClockTimeZoneSet", "Clock — set time zone");

    public static readonly TextDefinition LoadProfileCapture = entries.Text("ProfileLoadProfile1Capture", "Load profile 1 — capture now");

    public static readonly TextDefinition ConfirmClockSetNow = confirms.Text(
        "ClockTimeSetNow", "Set the meter's clock to the HES time?");

    public static readonly TextDefinition ConfirmClockSet = confirms.Text(
        "ClockTimeSet", "Set the meter's clock to {Value}?");

    public static readonly TextDefinition ConfirmRemoteDisconnect = confirms.Text(
        "DisconnectRemoteDisconnect", "Disconnect the supply at this meter? The customer loses power.");

    public static readonly TextDefinition ConfirmRemoteReconnect = confirms.Text(
        "DisconnectRemoteReconnect", "Reconnect the supply at this meter? Some meters then wait for a person to push their button.");

    public static readonly TextDefinition ConfirmTimeZoneSet = confirms.Text(
        "ClockTimeZoneSet", "Set the meter's time zone to {Value}?");

    public static readonly TextDefinition ConfirmLoadProfileCapture = confirms.Text(
        "ProfileLoadProfile1Capture", "Add one row to load profile 1 now?");

    private static readonly Dictionary<string, (TextDefinition Label, TextDefinition? Confirm)> byKey = new(StringComparer.Ordinal)
    {
        ["clock.time.get"] = (ClockGet, null),
        ["clock.time.set-now"] = (ClockSetNow, ConfirmClockSetNow),
        ["clock.time.set"] = (ClockSet, ConfirmClockSet),
        ["disconnect.output-state.get"] = (OutputStateGet, null),
        ["disconnect.control-state.get"] = (ControlStateGet, null),
        ["disconnect.remote-disconnect"] = (RemoteDisconnect, ConfirmRemoteDisconnect),
        ["disconnect.remote-reconnect"] = (RemoteReconnect, ConfirmRemoteReconnect),
        ["clock.time-zone.set"] = (TimeZoneSet, ConfirmTimeZoneSet),
        ["profile.load-profile-1.capture"] = (LoadProfileCapture, ConfirmLoadProfileCapture),
    };

    private static readonly Dictionary<string, TextDefinition> byResultCode = new(StringComparer.Ordinal)
    {
        ["HardwareFault"] = ResultHardwareFault,
        ["TemporaryFailure"] = ResultTemporaryFailure,
        ["ReadWriteDenied"] = ResultReadWriteDenied,
        ["UndefinedObject"] = ResultUndefinedObject,
        ["ObjectUndefined"] = ResultUndefinedObject,
        ["InconsistentClass"] = ResultInconsistentClass,
        ["UnavailableObject"] = ResultUnavailableObject,
        ["UnmatchedType"] = ResultUnmatchedType,
        ["AccessViolated"] = ResultAccessViolated,
        ["ScopeOfAccessViolated"] = ResultAccessViolated,
        ["DataBlockUnavailable"] = ResultDataBlockUnavailable,
        ["LongGetOrReadAborted"] = ResultLongGetOrReadAborted,
        ["NoLongGetOrReadInProgress"] = ResultNoLongGetOrReadInProgress,
        ["LongSetOrWriteAborted"] = ResultLongSetOrWriteAborted,
        ["NoLongSetOrWriteInProgress"] = ResultNoLongSetOrWriteInProgress,
        ["DataBlockNumberInvalid"] = ResultDataBlockNumberInvalid,
        ["OtherReason"] = ResultOtherReason,
    };

    private static readonly TextCategory classNames = category.Child("Classes");

    private static readonly TextCategory objectNames = category.Child("Objects");

    private static readonly TextCategory methodHelps = category.Child("Methods");

    public static readonly TextDefinition Index = category.Text("Index", "#");

    public static readonly TextDefinition Attribute = category.Text("Attribute", "Attribute");
    
    public static readonly TextDefinition Type = category.Text("Type", "Type");

    public static readonly TextDefinition Value = category.Text("Value", "Value");

    public static readonly TextDefinition Commands = category.Text("Commands", "Commands");

    public static readonly TextDefinition Method = category.Text("Method", "Method");

    public static readonly TextDefinition WhatItDoes = category.Text("WhatItDoes", "What it does");

    public static readonly TextDefinition GetAll = category.Text("GetAll", "Get all");

    public static readonly TextDefinition View = category.Text("View", "View");

    public static readonly TextDefinition Result = category.Text("Result", "Result");

    public static readonly TextDefinition ResultTable = category.Text("ResultTable", "Table");

    public static readonly TextDefinition RawXml = category.Text("RawXml", "Raw XML");

    public static readonly TextDefinition NoResult = category.Text("NoResult", "This request has no result.");

    public static readonly TextDefinition Filter = category.Text("Filter", "Filter objects");

    public static readonly TextDefinition AnyObject = category.Text("AnyObject", "Any object…");

    public static readonly TextDefinition AnyObjectHelp = category.Text(
        "AnyObjectHelp", "Send a request to an object that is not listed, by class id, OBIS code and index.");

    public static readonly TextDefinition NotRead = category.Text("NotRead", "Not read");

    public static readonly TextDefinition ReadAt = category.Text("ReadAt", "read {Time}");

    public static readonly TextDefinition RawValue = category.Text("RawValue", "raw {Value}");

    public static readonly TextDefinition NoMethods = category.Text("NoMethods", "{Class} has no methods.");

    public static readonly TextDefinition Static = category.Text("Static", "static");

    public static readonly TextDefinition Dynamic = category.Text("Dynamic", "dynamic");

    public static readonly TextDefinition ClassId = category.Text("ClassId", "class {ClassId}");

    public static readonly TextDefinition ClassVersion = category.Text("ClassVersion", "{Class} v{Version}");

    public static readonly TextDefinition TypedValueLabel = category.Text("TypedValueLabel", "Value ({DataType})");

    public static readonly TextDefinition UnknownClass = classNames.Text("Unknown", "Class {ClassId}");

    public static readonly TextDefinition ClassData = classNames.Text("Data", "Data");

    public static readonly TextDefinition ClassRegister = classNames.Text("Register", "Register");

    public static readonly TextDefinition ClassProfile = classNames.Text("ProfileGeneric", "Profile generic");

    public static readonly TextDefinition ClassClock = classNames.Text("Clock", "Clock");

    public static readonly TextDefinition ClassAssociation = classNames.Text("AssociationLn", "Association LN");

    public static readonly TextDefinition ClassDisconnect = classNames.Text("DisconnectControl", "Disconnect control");

    public static readonly TextDefinition ClassSapAssignment = classNames.Text("SapAssignment", "SAP assignment");

    public static readonly TextDefinition ClassPushSetup = classNames.Text("PushSetup", "Push setup");

    public static readonly TextDefinition ClassTcpUdpSetup = classNames.Text("TcpUdpSetup", "TCP-UDP setup");

    public static readonly TextDefinition ClassIpv4Setup = classNames.Text("Ipv4Setup", "IPv4 setup");

    public static readonly TextDefinition ClassSecuritySetup = classNames.Text("SecuritySetup", "Security setup");

    private static readonly Dictionary<ushort, TextDefinition> byClass = new()
    {
        [1] = ClassData,
        [3] = ClassRegister,
        [7] = ClassProfile,
        [8] = ClassClock,
        [15] = ClassAssociation,
        [17] = ClassSapAssignment,
        [40] = ClassPushSetup,
        [41] = ClassTcpUdpSetup,
        [42] = ClassIpv4Setup,
        [64] = ClassSecuritySetup,
        [70] = ClassDisconnect,
    };

    public static readonly TextDefinition ObjectAssociationCurrent = objectNames.Text("AssociationCurrent", "Current association");

    public static readonly TextDefinition ObjectDemandIntegrationPeriod = objectNames.Text("DemandIntegrationPeriod", "Demand integration period");

    public static readonly TextDefinition ObjectLoadProfileInterval = objectNames.Text("LoadProfileInterval", "Load profile interval");

    public static readonly TextDefinition ObjectActiveEnergyImport = objectNames.Text("ActiveEnergyImport", "Active energy import");

    public static readonly TextDefinition ObjectActiveEnergyExport = objectNames.Text("ActiveEnergyExport", "Active energy export");

    public static readonly TextDefinition ObjectActivePowerImport = objectNames.Text("ActivePowerImport", "Active power import");

    public static readonly TextDefinition ObjectVoltageL1 = objectNames.Text("VoltageL1", "Voltage L1");

    public static readonly TextDefinition ObjectLoadProfile1 = objectNames.Text("LoadProfile1", "Load profile 1");

    public static readonly TextDefinition ObjectStandardEventLog = objectNames.Text("StandardEventLog", "Standard event log");

    public static readonly TextDefinition ObjectClock = objectNames.Text("Clock", "Clock");

    public static readonly TextDefinition ObjectDisconnector = objectNames.Text("Disconnector", "Disconnector");

    public static readonly TextDefinition HelpM3x1 = methodHelps.Text("M3x1", "Sets the register back to its start value.");

    public static readonly TextDefinition HelpM7x1 = methodHelps.Text("M7x1", "Empties the buffer.");

    public static readonly TextDefinition HelpM7x2 = methodHelps.Text("M7x2", "Adds one row to the buffer now.");

    public static readonly TextDefinition HelpM8x1 = methodHelps.Text("M8x1", "Rounds the clock to the nearest quarter of an hour.");

    public static readonly TextDefinition HelpM8x2 = methodHelps.Text("M8x2", "Rounds the clock to the nearest measuring period.");

    public static readonly TextDefinition HelpM8x3 = methodHelps.Text("M8x3", "Rounds the clock to the nearest minute.");

    public static readonly TextDefinition HelpM8x4 = methodHelps.Text("M8x4", "Sets the clock to the preset time.");

    public static readonly TextDefinition HelpM8x5 = methodHelps.Text("M8x5", "Stores the time the clock jumps to when it is adjusted to the preset time.");

    public static readonly TextDefinition HelpM8x6 = methodHelps.Text("M8x6", "Moves the clock by a number of seconds.");

    public static readonly TextDefinition HelpM15x1 = methodHelps.Text("M15x1", "Answers the meter's authentication challenge.");

    public static readonly TextDefinition HelpM15x2 = methodHelps.Text("M15x2", "Changes the high-level security secret.");

    public static readonly TextDefinition HelpM15x3 = methodHelps.Text("M15x3", "Adds an object to the association.");

    public static readonly TextDefinition HelpM15x4 = methodHelps.Text("M15x4", "Removes an object from the association.");

    public static readonly TextDefinition HelpM15x5 = methodHelps.Text("M15x5", "Adds a user to the association.");

    public static readonly TextDefinition HelpM15x6 = methodHelps.Text("M15x6", "Removes a user from the association.");

    public static readonly TextDefinition HelpM17x1 = methodHelps.Text("M17x1", "Links a logical device to an address.");

    public static readonly TextDefinition HelpM40x1 = methodHelps.Text("M40x1", "Sends the push message now.");

    public static readonly TextDefinition HelpM42x1 = methodHelps.Text("M42x1", "Adds a multicast address.");

    public static readonly TextDefinition HelpM42x2 = methodHelps.Text("M42x2", "Removes a multicast address.");

    public static readonly TextDefinition HelpM42x3 = methodHelps.Text("M42x3", "Gives the number of multicast addresses.");

    public static readonly TextDefinition HelpM64x1 = methodHelps.Text("M64x1", "Makes the security policy stricter.");

    public static readonly TextDefinition HelpM64x2 = methodHelps.Text("M64x2", "Replaces one or more keys.");

    public static readonly TextDefinition HelpM64x3 = methodHelps.Text("M64x3", "Agrees on new keys with the meter.");

    public static readonly TextDefinition HelpM64x4 = methodHelps.Text("M64x4", "Makes the meter create a new key pair.");

    public static readonly TextDefinition HelpM64x5 = methodHelps.Text("M64x5", "Asks the meter for a certificate signing request.");

    public static readonly TextDefinition HelpM64x6 = methodHelps.Text("M64x6", "Stores a certificate in the meter.");

    public static readonly TextDefinition HelpM64x7 = methodHelps.Text("M64x7", "Reads a certificate from the meter.");

    public static readonly TextDefinition HelpM64x8 = methodHelps.Text("M64x8", "Removes a certificate from the meter.");

    public static readonly TextDefinition HelpM70x1 = methodHelps.Text("M70x1", "Opens the switch: the customer loses power.");

    public static readonly TextDefinition HelpM70x2 = methodHelps.Text("M70x2", "Closes the switch again, or lets a person close it at the meter.");

    private static readonly Dictionary<string, TextDefinition> byObject = new(StringComparer.Ordinal)
    {
        ["association.current"] = ObjectAssociationCurrent,
        ["data.demand-integration-period"] = ObjectDemandIntegrationPeriod,
        ["data.load-profile-interval"] = ObjectLoadProfileInterval,
        ["register.active-energy-import"] = ObjectActiveEnergyImport,
        ["register.active-energy-export"] = ObjectActiveEnergyExport,
        ["register.active-power-import"] = ObjectActivePowerImport,
        ["register.voltage-l1"] = ObjectVoltageL1,
        ["profile.load-profile-1"] = ObjectLoadProfile1,
        ["profile.standard-event-log"] = ObjectStandardEventLog,
        ["clock"] = ObjectClock,
        ["disconnector"] = ObjectDisconnector,
    };

    private static readonly Dictionary<(ushort ClassId, byte Index), TextDefinition> byMethod = new()
    {
        [(3, 1)] = HelpM3x1,
        [(7, 1)] = HelpM7x1,
        [(7, 2)] = HelpM7x2,
        [(8, 1)] = HelpM8x1,
        [(8, 2)] = HelpM8x2,
        [(8, 3)] = HelpM8x3,
        [(8, 4)] = HelpM8x4,
        [(8, 5)] = HelpM8x5,
        [(8, 6)] = HelpM8x6,
        [(15, 1)] = HelpM15x1,
        [(15, 2)] = HelpM15x2,
        [(15, 3)] = HelpM15x3,
        [(15, 4)] = HelpM15x4,
        [(15, 5)] = HelpM15x5,
        [(15, 6)] = HelpM15x6,
        [(17, 1)] = HelpM17x1,
        [(40, 1)] = HelpM40x1,
        [(42, 1)] = HelpM42x1,
        [(42, 2)] = HelpM42x2,
        [(42, 3)] = HelpM42x3,
        [(64, 1)] = HelpM64x1,
        [(64, 2)] = HelpM64x2,
        [(64, 3)] = HelpM64x3,
        [(64, 4)] = HelpM64x4,
        [(64, 5)] = HelpM64x5,
        [(64, 6)] = HelpM64x6,
        [(64, 7)] = HelpM64x7,
        [(64, 8)] = HelpM64x8,
        [(70, 1)] = HelpM70x1,
        [(70, 2)] = HelpM70x2,
    };

    /// <summary>The name of interface class <paramref name="classId"/>, or null for a class none is declared for.</summary>
    public static TextDefinition? ClassName(ushort classId) => byClass.GetValueOrDefault(classId);

    /// <summary>The name of the object the standard lists as <paramref name="key"/>, or null for a key none is declared for.</summary>
    public static TextDefinition? ObjectName(string key) => byObject.GetValueOrDefault(key);

    /// <summary>What method <paramref name="index"/> of class <paramref name="classId"/> does, or null when none is declared.</summary>
    public static TextDefinition? MethodHelp(ushort classId, byte index) => byMethod.GetValueOrDefault((classId, index));

    /// <summary>The text of a stored data-access or action result name, or null for a name none is declared for.</summary>
    public static TextDefinition? ResultCodeText(string resultCode) => byResultCode.GetValueOrDefault(resultCode);

    /// <summary>The label of the catalog entry <paramref name="key"/>, or null for a key no catalog declares.</summary>
    public static TextDefinition? EntryLabel(string key) => byKey.TryGetValue(key, out (TextDefinition Label, TextDefinition? Confirm) texts) ? texts.Label : null;

    /// <summary>What the person confirms before entry <paramref name="key"/> is sent, or null when it has no text of its own.</summary>
    public static TextDefinition? EntryConfirm(string key) => byKey.TryGetValue(key, out (TextDefinition Label, TextDefinition? Confirm) texts) ? texts.Confirm : null;

    /// <summary>The name of a request status. A request that takes a slot of a gateway waits for that gateway.</summary>
    public static TextDefinition StatusText(CosemRequestStatus status, bool throughGateway) => status switch
    {
        CosemRequestStatus.Pending when throughGateway => StatusPendingGateway,
        CosemRequestStatus.Pending => StatusPending,
        CosemRequestStatus.Claimed => StatusClaimed,
        CosemRequestStatus.Succeeded => StatusSucceeded,
        CosemRequestStatus.Failed => StatusFailed,
        CosemRequestStatus.Expired => StatusExpired,
        _ => StatusCancelled,
    };
}
