namespace Sergin.MeterMinder.Connector.Infrastructure.CosemRequests;

/// <summary>
/// The Connector side of <c>cn.cosem_request</c>: claim the pending requests of the meters connected here, then complete
/// each or hand it back. Every change is one statement conditional on the status it expects, so a row the task side
/// expired or failed meanwhile is left as it is.
/// </summary>
public interface ICosemRequestQueue
{
    /// <summary>
    /// Claims up to <paramref name="max"/> pending requests for <paramref name="names"/>, oldest first, stamping
    /// <c>claimed_by</c> and the database's <c>now()</c>. Rows another claimer holds are skipped, never shared.
    /// </summary>
    Task<IReadOnlyList<CosemWork>> ClaimAsync(IReadOnlyCollection<string> names, string claimedBy, int max, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the outcome of a claimed request (succeeded or failed) and notifies <c>cn_cosem_result</c> in the same
    /// transaction. False when the row is no longer claimed; nothing changes then.
    /// </summary>
    Task<bool> CompleteAsync(Guid id, bool succeeded, string? resultCode, string? resultXml, string? error, CancellationToken cancellationToken);

    /// <summary>Hands a claimed request back: <c>claimed → pending</c>. False when the row is no longer claimed.</summary>
    Task<bool> ReleaseAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Returns when a request may be waiting (a <c>cn_cosem_request</c> notification) or after <paramref name="max"/>.</summary>
    Task WaitForWorkAsync(TimeSpan max, CancellationToken cancellationToken);
}
