using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Application.Localizations.Common;
using ObjectListStateKind = Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists.ObjectListState;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;

/// <summary>
/// The DeviceProfile aggregate's texts: its fields (the commands', the detail's and the list's), its name, its status
/// values and its own error messages; the pages' texts are <c>DeviceProfileUiTexts</c>, in the Blazor RCL.
/// </summary>
public static class DeviceProfileTexts
{
    public static readonly TextCategory Category = TextCategory.Create("DeviceCommunication", "DeviceProfiles");

    private static readonly TextCategory errors = Category.Child("Errors");

    private static readonly TextCategory statuses = Category.Child("Statuses");

    public static readonly FieldText DeviceId = Category.Field("DeviceId", "Device");

    public static readonly FieldText DeviceIdText = Category.Field("DeviceIdText", "Device");

    public static readonly FieldText ModelName = Category.Field("ModelName", "Model");

    public static readonly FieldText ManufacturerName = Category.Field("ManufacturerName", "Manufacturer");

    public static readonly FieldText LogicalDeviceName = Category.Field("LogicalDeviceName", "Logical device name");

    public static readonly FieldText SystemTitleHex = Category.Field("SystemTitleHex", "System title");

    public static readonly FieldText ConnectionProfileId = Category.Field("ConnectionProfileId", "Connection profile");

    public static readonly FieldText ConnectionProfileName = Category.Field("ConnectionProfileName", "Connection profile");

    public static readonly FieldText Status = Category.Field("Status", "Status");

    public static readonly FieldText PendingReason = Category.Field("PendingReason", "Pending because");

    public static readonly EnumTexts<DeviceProfilePendingReason> PendingReasonValues = Category.Values(
        (DeviceProfilePendingReason.NoName, "No name", null),
        (DeviceProfilePendingReason.NameInvalidForStandard, "Name not valid for the device standard", null),
        (DeviceProfilePendingReason.NoSystemTitle, "No system title", null),
        (DeviceProfilePendingReason.SystemTitleInUse, "System title used by another device", null),
        (DeviceProfilePendingReason.KeyMissing, "A key is missing", null),
        (DeviceProfilePendingReason.NoGatewayAddress, "The meter is under a gateway and has no address there", null),
        (DeviceProfilePendingReason.PasswordMissing, "The password is missing", null));

    public static readonly FieldText Standard = Category.Field("Standard", "Device standard");

    public static readonly FieldText ConnectionProfileSource = Category.Field("ConnectionProfileSource", "Connection profile from");

    /// <summary>Where a value the detail shows comes from; <c>Default</c> is the connection profile's only.</summary>
    public static readonly EnumTexts<ValueSource> ValueSourceValues = Category.Values(
        (ValueSource.Own, "Own", null),
        (ValueSource.FromModel, "From model", null),
        (ValueSource.Default, "Default", null),
        (ValueSource.NotSet, "Not set", null),
        (ValueSource.FromFirmware, "From firmware", null));

    public static readonly FieldText EncryptionKeySet = Category.Field("EncryptionKeySet", "Encryption key");

    public static readonly FieldText AuthenticationKeySet = Category.Field("AuthenticationKeySet", "Authentication key");

    public static readonly FieldText MasterKeySet = Category.Field("MasterKeySet", "Master key");

    public static readonly FieldText HighestPushCounter = Category.Field("HighestPushCounter", "Highest push counter");

    public static readonly FieldText LastReadAtUtc = Category.Field("LastReadAtUtc", "Last read");

    public static readonly FieldText ObjectListState = Category.Field("ObjectListState", "Object list");

    /// <summary>How the objects the meter listed compare with its expected firmware's list.</summary>
    public static readonly EnumTexts<ObjectListStateKind> ObjectListStateValues = Category.Values(
        (ObjectListStateKind.NoFirmwareList, "No firmware list", null),
        (ObjectListStateKind.NotDiscovered, "Not discovered", null),
        (ObjectListStateKind.Matches, "Matches", null),
        (ObjectListStateKind.Differs, "Differs", null));

    /// <summary>The list filter that keeps the devices whose object list differs.</summary>
    public static readonly FieldText ObjectListDiffers = Category.Field("ObjectListDiffers", "Object list differs");

    /// <summary>The list filter by the firmware version a device is expected to run.</summary>
    public static readonly FieldText ExpectedFirmwareId = Category.Field("ExpectedFirmwareId", "Firmware");

    public static readonly FieldText EncryptionKeyHex = Category.Field("EncryptionKeyHex", "Encryption key");

    public static readonly FieldText AuthenticationKeyHex = Category.Field("AuthenticationKeyHex", "Authentication key");

    public static readonly FieldText MasterKeyHex = Category.Field("MasterKeyHex", "Master key");

    /// <summary>What a device that signs in with one is signed in to with, in place of the keys.</summary>
    public static readonly FieldText Password = Category.Field("Password", "Password");

    public static readonly FieldText NetworkId = Category.Field(
        "NetworkId", "Network id", hint: "0 when the gateway/DCU has one network.");

    public static readonly FieldText PhysicalAddressHex = Category.Field(
        "PhysicalAddressHex", "Physical address", hint: "1 to 32 bytes in hexadecimal, such as 0A 0B 0C 01.");

    public static readonly FieldText CatalogEntry = Category.Field("CatalogEntry", "Object");

    public static readonly FieldText Clock = Category.Field("Clock", "Clock value");

    public static readonly FieldText Value = Category.Field("Value", "Value");

    /// <summary>The logical device name typed to confirm a request that can cut the device off.</summary>
    public static readonly FieldText ConfirmedName = Category.Field("ConfirmedName", "Device name");

    /// <summary>True when the value of a write is protected; no page shows it.</summary>
    public static readonly FieldText ValueIsProtected = Category.Field("ValueIsProtected", "Value is protected");

    public static readonly FieldText Operation = Category.Field("Operation", "Operation");

    /// <summary>A COSEM request's operation, as the free-form request and the request history show it.</summary>
    public static readonly EnumTexts<CosemOperation> OperationValues = Category.Values(
        (CosemOperation.Get, "Get", null),
        (CosemOperation.Set, "Set", null),
        (CosemOperation.Action, "Action", null));

    public static readonly FieldText ClassId = Category.Field("ClassId", "Class id", hint: "1 to 65535, such as 8 for the clock.");

    public static readonly FieldText Obis = Category.Field("Obis", "OBIS code", placeholder: "0-0:1.0.0.255");

    public static readonly FieldText Index = Category.Field("Index", "Attribute or method index");

    public static readonly FieldText ValueXml = Category.Field(
        "ValueXml", "Value (XML)", hint: "One data element, such as <Int8 Value=\"00\" />.");

    public static readonly TextDefinition Singular = Category.Text("Singular", "Device profile");

    public static readonly TextDefinition Pending = statuses.Text("Pending", "Pending");

    public static readonly TextDefinition Ready = statuses.Text("Ready", "Ready");

    /// <summary><c>SetDeviceKeysCommandValidator</c>: a key given is not 32 hex digits.</summary>
    public static readonly TextDefinition KeyFormat = errors.Text("KeyFormat", "A key is 32 hexadecimal digits (16 bytes).");

    /// <summary>The Set password validators, a device's own and a model's default: the text is no <c>DevicePassword</c>.</summary>
    public static readonly TextDefinition PasswordFormat = errors.Text(
        "PasswordFormat", "Enter 1 to 32 characters: letters, digits, signs or spaces, in ASCII.");

    /// <summary>
    /// <c>SyncFromDeviceManagementCommandHandler</c>: a profile was opened or named, or a copied row written, elsewhere during
    /// the attempt, which saved nothing. The task retries it; the run fails with it only when no attempt is left.
    /// </summary>
    public static readonly TextDefinition ChangedMeanwhile = errors.Text(
        "ChangedMeanwhile",
        "Device profiles or names were written meanwhile, so this attempt saved nothing. It is tried again.");

    /// <summary><c>DeviceStandardErrorKeys.NameInvalid</c>: the name is not valid for the device's standard.</summary>
    public static readonly TextDefinition NameInvalidForStandard = errors.Text(
        "NameInvalidForStandard", "'{PropertyName}' is not a valid name for this device standard.");

    /// <summary><c>DeviceStandardErrorKeys.SystemTitleRequired</c>: a standard that does not derive the title was given none.</summary>
    public static readonly TextDefinition SystemTitleRequired = errors.Text(
        "SystemTitleRequired", "A system title is required for this device standard.");

    /// <summary><c>UpdateDeviceProfileCommandValidator</c>: a title entered is not 16 hex digits.</summary>
    public static readonly TextDefinition SystemTitleFormat = errors.Text(
        "SystemTitleFormat", "A system title is 16 hexadecimal digits (8 bytes).");

    /// <summary><c>UpdateDeviceProfileCommandValidator</c>: a title entered for a device whose standard derives it.</summary>
    public static readonly TextDefinition SystemTitleDerived = errors.Text(
        "SystemTitleDerived", "The system title follows from the name for this device standard.");

    /// <summary><c>DeviceProfileErrorKeys.GatewayAddressFormat</c>: a text that is no physical address.</summary>
    public static readonly TextDefinition GatewayAddressFormat = errors.Text(
        "GatewayAddressFormat", "A physical address is 1 to 32 bytes, entered as pairs of hexadecimal digits.");

    /// <summary><c>SetGatewayAddressCommand</c>: another live meter of the gateway has the address on that network.</summary>
    public static readonly TextDefinition GatewayAddressTaken = errors.Text(
        "GatewayAddressTaken", "Another meter of this Gateway/DCU already has the address {Address} on network {NetworkId}.");

    /// <summary><c>SetGatewayAddressCommandValidator</c>: the device connects itself.</summary>
    public static readonly TextDefinition NotUnderGateway = errors.Text(
        "NotUnderGateway", "This device is not registered under a Gateway/DCU, so it has no address there.");

    /// <summary><c>Cosem.RequestInProgress</c>: the profile already has a pending or claimed COSEM request.</summary>
    public static readonly ErrorTextPair RequestInProgress = Pair(
        "RequestInProgress", "Request in progress", "This device already has a COSEM request in progress. Wait for it to finish.");

    /// <summary><c>Cosem.NotPermittedOnScope</c>: the caller holds the COSEM right, but not on the current scope.</summary>
    public static readonly ErrorTextPair NotPermittedOnScope = Pair(
        "NotPermittedOnScope", "Not allowed in this scope", "You do not hold this COSEM right in the current scope.");

    /// <summary><c>DeviceProfiles.NotPermittedOnScope</c>: the caller holds the profile command's right, but not on the current scope.</summary>
    public static readonly ErrorTextPair ProfileNotPermittedOnScope = Pair(
        "ProfileNotPermittedOnScope", "Not allowed in this scope", "You do not hold this right in the device's scope.");

    /// <summary><c>Cosem.UnknownEntry</c>: the catalog entry is not in the device standard's catalog.</summary>
    public static readonly ErrorTextPair UnknownEntry = Pair(
        "UnknownEntry", "Unknown object", "This object is not in the catalog of the device's standard.");

    /// <summary><c>Cosem.WrongOperation</c>: the catalog entry does not allow what the command does.</summary>
    public static readonly ErrorTextPair WrongOperation = Pair(
        "WrongOperation", "Wrong operation", "This object does not allow this operation.");

    /// <summary><c>Cosem.NeedsSelectiveAccess</c>: the attribute is read by date or by entry, not by a plain Get.</summary>
    public static readonly ErrorTextPair NeedsSelectiveAccess = Pair(
        "NeedsSelectiveAccess", "Needs selective access", "Read this attribute by date or by rows.");

    /// <summary><c>Cosem.SelectionNotAllowed</c>: a selection was given for an attribute that is not a profile buffer.</summary>
    public static readonly ErrorTextPair SelectionNotAllowed = Pair(
        "SelectionNotAllowed", "Selection not allowed", "Only a profile buffer is read by date or by rows.");

    /// <summary><c>Cosem.SelectionInvalid</c>: the selection is not one valid date range or entry range.</summary>
    public static readonly ErrorTextPair SelectionInvalid = Pair(
        "SelectionInvalid", "Selection not valid", "Give a date range of at most 31 days, or at most 1000 rows, oldest first.");

    /// <summary><c>Cosem.NeedsMeterSelection</c>: the attribute holds rows of many meters, so one meter and a time range are needed.</summary>
    public static readonly ErrorTextPair NeedsMeterSelection = Pair(
        "NeedsMeterSelection", "Needs a meter and dates", "Read this attribute by meter and date.");

    /// <summary><c>Cosem.SelectionNotAllowed</c>, for a meter and dates given for an attribute that is not read by them.</summary>
    public static readonly TextDefinition CosemMeterSelectionNotAllowed = errors.Text(
        "CosemMeterSelectionNotAllowed", "This attribute is not read by meter.");

    /// <summary><c>Cosem.SelectionInvalid</c>, for a meter and dates.</summary>
    public static readonly TextDefinition CosemMeterSelectionInvalid = errors.Text(
        "CosemMeterSelectionInvalid", "Give a meter number of at most 32 characters and a date range of at most 31 days, oldest first.");

    /// <summary><c>Cosem.ProfileNotReady</c>: the device profile is Pending.</summary>
    public static readonly ErrorTextPair ProfileNotReady = Pair(
        "ProfileNotReady", "Device not ready", "The device profile is not Ready, so the meter cannot be reached.");

    /// <summary><c>Cosem.NotConnected</c>: no Connector took the request in time.</summary>
    public static readonly ErrorTextPair NotConnected = Pair(
        "NotConnected", "Meter not connected", "The meter is not connected.");

    /// <summary><c>Cosem.GatewayNotConnected</c>: no Connector took the request of a meter under a gateway in time.</summary>
    public static readonly ErrorTextPair GatewayNotConnected = Pair(
        "GatewayNotConnected", "Gateway not connected", "The gateway of this meter is not connected.");

    /// <summary>The Connector, before it sends: the meter's gateway or address is no longer the one the request was taken for.</summary>
    public static readonly TextDefinition GatewayLinkChanged = errors.Text(
        "GatewayLinkChanged", "The meter's gateway or address changed. Send the request again.");

    /// <summary>The Connector, before it sends: the meter's profile cannot be used (Pending, retired, or its keys cannot be read).</summary>
    public static readonly TextDefinition MeterNotReady = errors.Text("MeterNotReady", "The meter is not ready.");

    /// <summary>The Connector, before it sends: the meter's gateway is deleted or has no profile.</summary>
    public static readonly TextDefinition GatewayUnknown = errors.Text(
        "GatewayUnknown", "The gateway of this meter was removed or is not set up in Device Communication.");

    /// <summary>The Connector: the answer that came through the gateway carries another request's invoke id.</summary>
    public static readonly TextDefinition AnswerToEarlierRequest = errors.Text(
        "AnswerToEarlierRequest", "The answer belongs to an earlier request. The meter may have carried this one out.");

    /// <summary>The Connector: what came through the gateway could not be read, which a late answer to an earlier request can cause.</summary>
    public static readonly TextDefinition AnswerUnreadable = errors.Text(
        "AnswerUnreadable",
        "The meter's answer could not be read. It may belong to an earlier request. The meter may have carried this one out. Wait a moment before you send again.");

    /// <summary>The Connector: no answer came through the gateway within the meter's response timeout.</summary>
    public static readonly TextDefinition MeterTimedOut = errors.Text(
        "MeterTimedOut", "The meter did not answer in time. It may have carried the request out.");

    /// <summary>The Connector: the connection closed after the exchange began and before the answer, as when a DCU restarts.</summary>
    public static readonly TextDefinition ConnectionLost = errors.Text(
        "ConnectionLost", "The connection closed before the answer came. The device may have carried the request out.");

    /// <summary>The Connector: the request for a meter behind a gateway could not be built or encoded, so nothing of it left.</summary>
    public static readonly TextDefinition RequestNotSent = errors.Text(
        "RequestNotSent", "The request could not be prepared. It was not sent to the meter.");

    /// <summary>The Connector, before it sends: the request is larger than the device takes in one piece.</summary>
    public static readonly TextDefinition CosemRequestTooLarge = errors.Text(
        "CosemRequestTooLarge", "Too large for one request. Send fewer meters.");

    /// <summary><c>Cosem.ConnectorSilent</c>: a Connector took the request and stopped answering.</summary>
    public static readonly ErrorTextPair ConnectorSilent = Pair(
        "ConnectorSilent", "Connector not answering", "The Connector stopped answering.");

    /// <summary><c>Cosem.DeviceAnswered</c>: the meter answered with an error result, named by <c>{ResultCode}</c>.</summary>
    public static readonly ErrorTextPair DeviceAnswered = Pair(
        "DeviceAnswered", "The meter refused", "The meter answered {ResultCode}.");

    /// <summary><c>Cosem.RequestFailed</c>: the Connector could not finish the request, for the reason <c>{Error}</c> names.</summary>
    public static readonly ErrorTextPair RequestFailed = Pair(
        "RequestFailed", "Request failed", "The request failed: {Error}");

    /// <summary><c>Cosem.RunItemNotFound</c>: the run item a request is queued for does not exist.</summary>
    public static readonly ErrorTextPair RunItemNotFound = Pair(
        "RunItemNotFound", "Task run not found", "The task run this request belongs to does not exist.");

    /// <summary>The COSEM request validators, at the start: DeviceManagement did not answer whether the device is in reach.</summary>
    public static readonly TextDefinition CosemDeviceManagementUnavailable = errors.Text(
        "CosemDeviceManagementUnavailable", "Device Management did not answer. Try again.");

    /// <summary>The COSEM request validators: a value the command carries does not fit the catalog entry it names.</summary>
    public static readonly TextDefinition CosemValueNotExpected = errors.Text(
        "CosemValueNotExpected", "This object takes no entered value.");

    /// <summary>The COSEM request validators: a clock value is required for this catalog entry.</summary>
    public static readonly TextDefinition CosemClockRequired = errors.Text(
        "CosemClockRequired", "Enter the date, time and deviation to set.");

    /// <summary>The COSEM request validators: a typed value is required for this catalog entry.</summary>
    public static readonly TextDefinition CosemValueRequired = errors.Text(
        "CosemValueRequired", "Enter a value.");

    /// <summary>The COSEM request validators: this catalog entry takes no typed value.</summary>
    public static readonly TextDefinition CosemValueRefused = errors.Text(
        "CosemValueRefused", "This command takes no typed value.");

    /// <summary>The COSEM request validators: a typed value does not fit the attribute's data type.</summary>
    public static readonly TextDefinition CosemValueFormat = errors.Text(
        "CosemValueFormat", "Enter a {DataType} value.");

    /// <summary><c>WriteCosemObjectCommandValidator</c>: a shaped value is missing, badly formed or out of its limits.</summary>
    public static readonly TextDefinition CosemValueShape = errors.Text(
        "CosemValueShape", "The value is missing or out of its limits.");

    /// <summary><c>WriteCosemObjectCommandValidator</c>: as <see cref="CosemValueShape"/>, for the part at <c>{Path}</c>.</summary>
    public static readonly TextDefinition CosemValueShapeAt = errors.Text(
        "CosemValueShapeAt", "The value at {Path} is missing or out of its limits.");

    /// <summary><c>WriteCosemObjectCommandValidator</c>: a value with a secret came in clear.</summary>
    public static readonly TextDefinition CosemValueMustBeProtected = errors.Text(
        "CosemValueMustBeProtected", "This value holds a secret, so it must be protected before it is sent.");

    /// <summary><c>SendCosemRequestCommandValidator</c>: a free-form write of a value with a secret.</summary>
    public static readonly TextDefinition CosemSecretFreeForm = errors.Text(
        "CosemSecretFreeForm", "This value holds a secret. Use the ready-made command.");

    /// <summary>The Connector's error for an answer that holds a secret and is not of the documented form.</summary>
    public static readonly TextDefinition CosemSecretUnreadable = errors.Text(
        "CosemSecretUnreadable", "The answer holds a secret and could not be read, so it was not stored.");

    /// <summary><c>WriteCosemObjectCommandValidator</c>: a strong entry without the device's own name typed.</summary>
    public static readonly TextDefinition CosemConfirmName = errors.Text(
        "CosemConfirmName", "Type {Name} to confirm.");

    /// <summary>The COSEM request validators: a clock deviation outside -720 to +840 minutes.</summary>
    public static readonly TextDefinition CosemDeviationRange = errors.Text(
        "CosemDeviationRange", "The deviation is -720 to +840 minutes, or not specified.");

    /// <summary><c>SendCosemRequestCommandValidator</c>: the OBIS code is not six groups.</summary>
    public static readonly TextDefinition CosemObisFormat = errors.Text(
        "CosemObisFormat", "An OBIS code is six groups, such as 0-0:1.0.0.255 or 0.0.1.0.0.255.");

    /// <summary><c>SendCosemRequestCommandValidator</c>: a value given for a Get.</summary>
    public static readonly TextDefinition CosemValueRefusedForGet = errors.Text(
        "CosemValueRefusedForGet", "A Get sends no value.");

    /// <summary><c>SendCosemRequestCommandValidator</c>: a Set without a value.</summary>
    public static readonly TextDefinition CosemValueRequiredForSet = errors.Text(
        "CosemValueRequiredForSet", "A Set needs a value.");

    /// <summary><c>SendCosemRequestCommandValidator</c>: the value is not one GXDLMS data element.</summary>
    public static readonly TextDefinition CosemValueXmlFormat = errors.Text(
        "CosemValueXmlFormat", "The value must be one GXDLMS data element, such as <Int8 Value=\"00\" />.");

    // An error's title and detail, under errors.<code>.title|detail.
    private static ErrorTextPair Pair(string code, string title, string detail)
    {
        TextCategory error = errors.Child(code);

        return new ErrorTextPair(error.Text("Title", title), error.Text("Detail", detail));
    }
}
