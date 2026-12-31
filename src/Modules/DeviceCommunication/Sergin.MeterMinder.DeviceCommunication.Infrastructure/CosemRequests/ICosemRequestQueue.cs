namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;

/// <summary>A gateway connected here and how many more associations it can serve now.</summary>
public sealed record GatewayCapacity(string GatewayName, int FreeSlots);

/// <summary>
/// The Connector side of <c>dc.cosem_request</c>: claim the pending requests of the meters connected here, start each, then
/// complete it or hand it back. Every change is one statement conditional on the status it expects and, after the claim, on
/// the claimer, so a row the task side expired or failed meanwhile, or another claimer holds, is left as it is.
/// </summary>
public interface ICosemRequestQueue
{
    /// <summary>
    /// Claims pending requests, oldest first, stamping <c>claimed_by</c> and the database's <c>now()</c>: up to
    /// <paramref name="max"/> for the devices of <paramref name="directNames"/> that are under no gateway, and for each of
    /// <paramref name="gateways"/> up to its free slots, for the meters under it and for the gateway itself. Which way a meter is
    /// reached is its profile's link at the time of the claim, not the connections it has. Rows another claimer holds are
    /// skipped, never shared, and so are rows with no sign of life within the unclaimed window: they are stale, never sent.
    /// </summary>
    /// <param name="directNames">Never a gateway's name: its own requests take a slot, so they are claimed through <paramref name="gateways"/>.</param>
    Task<IReadOnlyList<CosemWork>> ClaimAsync(
        IReadOnlyCollection<string> directNames, IReadOnlyCollection<GatewayCapacity> gateways, string claimedBy, int max, CancellationToken cancellationToken);

    /// <summary>
    /// Gives a sign of life, on the database's clock, to the pending requests of the meters under <paramref name="gatewayNames"/>
    /// (and of those gateways) that are still within the unclaimed window, and to the requests of <paramref name="inFlight"/>
    /// still claimed by <paramref name="claimedBy"/>. A request that is finished, or already stale, is left as it is.
    /// </summary>
    Task TouchAsync(IReadOnlyCollection<string> gatewayNames, IReadOnlyCollection<Guid> inFlight, string claimedBy, CancellationToken cancellationToken);

    /// <summary>
    /// Called once the meter's lock is held, just before the send: true while the row is still claimed by
    /// <paramref name="claimedBy"/>, and the claim is restamped with the database's <c>now()</c>, so the task side measures
    /// silence from the start of the send. False when the task side failed or expired it meanwhile: then it is not sent.
    /// </summary>
    Task<bool> StartAsync(Guid id, string claimedBy, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the outcome of a claimed request (succeeded or failed) and notifies <c>dc_cosem_result</c> in the same
    /// transaction. False when the row is no longer claimed by <paramref name="claimedBy"/>; nothing changes then.
    /// </summary>
    /// <remarks>
    /// <paramref name="connectedAtUtc"/> is the start of the connection the request was sent on: a meter's list is stamped with the
    /// firmware it reported on that connection.
    /// </remarks>
    Task<bool> CompleteAsync(
        Guid id, string claimedBy, bool succeeded, string? resultCode, string? resultXml, string? error, DateTime connectedAtUtc, CancellationToken cancellationToken);

    /// <summary>Hands a claimed request back: <c>claimed → pending</c>. False when the row is no longer claimed by <paramref name="claimedBy"/>.</summary>
    Task<bool> ReleaseAsync(Guid id, string claimedBy, CancellationToken cancellationToken);

    /// <summary>Returns when a request may be waiting (a <c>dc_cosem_request</c> notification) or after <paramref name="max"/>.</summary>
    Task WaitForWorkAsync(TimeSpan max, CancellationToken cancellationToken);
}
