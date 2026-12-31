namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

/// <summary>
/// The codes a COSEM request is refused or fails with. A refusal before the run starts is a validation error whose code
/// is one of these; a failed run item carries one as its error code.
/// </summary>
public static class CosemErrorCodes
{
    /// <summary>The profile already has a pending or claimed request.</summary>
    public const string RequestInProgress = "Cosem.RequestInProgress";

    /// <summary>The caller holds the command's COSEM right, but not on the current scope, the one the device is reached through.</summary>
    public const string NotPermittedOnScope = "Cosem.NotPermittedOnScope";

    /// <summary>The catalog entry is not in the device standard's catalog.</summary>
    public const string UnknownEntry = "Cosem.UnknownEntry";

    /// <summary>The catalog entry's operation is not the command's (a Set entry sent as a read, or the other way round).</summary>
    public const string WrongOperation = "Cosem.WrongOperation";

    /// <summary>The attribute is read by date or by entry (a profile generic buffer), which a plain Get does not do.</summary>
    public const string NeedsSelectiveAccess = "Cosem.NeedsSelectiveAccess";

    /// <summary>The attribute is read by meter and date, and the command does not name them.</summary>
    public const string NeedsMeterSelection = "Cosem.NeedsMeterSelection";

    /// <summary>A selection was given for an attribute that is not read by date or by entry.</summary>
    public const string SelectionNotAllowed = "Cosem.SelectionNotAllowed";

    /// <summary>The selection is not exactly one well-formed date range or entry range within the limits.</summary>
    public const string SelectionInvalid = "Cosem.SelectionInvalid";

    /// <summary>The device profile is Pending.</summary>
    public const string ProfileNotReady = "Cosem.ProfileNotReady";

    /// <summary>No Connector took the request in time: the meter is not connected.</summary>
    public const string NotConnected = "Cosem.NotConnected";

    /// <summary>No Connector took the request in time, and the meter is under a gateway: the gateway is not connected.</summary>
    public const string GatewayNotConnected = "Cosem.GatewayNotConnected";

    /// <summary>A Connector took the request and stopped answering.</summary>
    public const string ConnectorSilent = "Cosem.ConnectorSilent";

    /// <summary>The meter answered with an error result; the description carries the result code.</summary>
    public const string DeviceAnswered = "Cosem.DeviceAnswered";

    /// <summary>The Connector could not finish the request (the meter dropped the connection, say); the description says why.</summary>
    public const string RequestFailed = "Cosem.RequestFailed";

    /// <summary>The run item a request is queued for does not exist.</summary>
    public const string RunItemNotFound = "Cosem.RunItemNotFound";
}
