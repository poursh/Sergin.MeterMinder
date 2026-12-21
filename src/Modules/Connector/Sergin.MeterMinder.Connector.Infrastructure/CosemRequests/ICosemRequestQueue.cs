namespace Sergin.MeterMinder.Connector.Infrastructure.CosemRequests;

/// <summary>
/// The Connector side of <c>cn.cosem_request</c>: claim the pending requests of the meters connected here, start each, then
/// complete it or hand it back. Every change is one statement conditional on the status it expects and, after the claim, on
/// the claimer, so a row the task side expired or failed meanwhile, or another claimer holds, is left as it is.
/// </summary>
public interface ICosemRequestQueue
{
    /// <summary>
    /// Claims up to <paramref name="max"/> pending requests for <paramref name="names"/>, oldest first, stamping
    /// <c>claimed_by</c> and the database's <c>now()</c>. Rows another claimer holds are skipped, never shared, and so are
    /// rows queued longer ago than the unclaimed window: they are stale, never sent.
    /// </summary>
    Task<IReadOnlyList<CosemWork>> ClaimAsync(IReadOnlyCollection<string> names, string claimedBy, int max, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the outcome of a claimed request (succeeded or failed) and notifies <c>cn_cosem_result</c> in the same
    /// transaction. False when the row is no longer claimed by <paramref name="claimedBy"/>; nothing changes then.
    /// </summary>
    /// <summary>
    /// Called once the meter's lock is held, just before the send: true while the row is still claimed by
    /// <paramref name="claimedBy"/>, and the claim is restamped with the database's <c>now()</c>, so the task side measures
    /// silence from the start of the send. False when the task side failed or expired it meanwhile: then it is not sent.
    /// </summary>
    Task<bool> StartAsync(Guid id, string claimedBy, CancellationToken cancellationToken);

    /// <remarks>
    /// <paramref name="connectedAtUtc"/> is the start of the connection the request was sent on: a meter's list is stamped with the
    /// firmware it reported on that connection.
    /// </remarks>
    Task<bool> CompleteAsync(
        Guid id, string claimedBy, bool succeeded, string? resultCode, string? resultXml, string? error, DateTime connectedAtUtc, CancellationToken cancellationToken);

    /// <summary>Hands a claimed request back: <c>claimed → pending</c>. False when the row is no longer claimed by <paramref name="claimedBy"/>.</summary>
    Task<bool> ReleaseAsync(Guid id, string claimedBy, CancellationToken cancellationToken);

    /// <summary>Returns when a request may be waiting (a <c>cn_cosem_request</c> notification) or after <paramref name="max"/>.</summary>
    Task WaitForWorkAsync(TimeSpan max, CancellationToken cancellationToken);
}
