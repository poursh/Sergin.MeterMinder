namespace Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;

/// <summary>
/// How long a COSEM request may stay unfinished, both measured on the database's clock.
/// </summary>
/// <param name="Unclaimed">
/// A pending request older than this, counted from when it was queued, is "not connected": it expires, and no Connector
/// claims it any more (<see cref="CosemOptions.UnclaimedSeconds"/>).
/// </param>
/// <param name="Silent">
/// A claimed request older than this, counted from the claim (or the start of its send), is "the Connector stopped
/// answering": it fails (the connection profile's response timeout plus <see cref="CosemOptions.ClaimedGraceSeconds"/>).
/// </param>
public sealed record CosemLimits(TimeSpan Unclaimed, TimeSpan Silent);
