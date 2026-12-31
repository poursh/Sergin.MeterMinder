using Sergin.MeterMinder.DeviceCommunication.Domain.CosemRequests;

namespace Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;

/// <summary>
/// The task side of <c>dc.cosem_request</c>: queue a request, read it back, and move it between statuses. Every change is one
/// conditional statement, and each runs <c>pg_notify</c> in its own transaction, so the Connector hears of a change only once
/// it is committed.
/// </summary>
public interface ICosemRequestStore
{
    /// <summary>
    /// Inserts <paramref name="request"/> and notifies <c>dc_cosem_request</c>, unless a row already exists for its run item:
    /// that row is returned unchanged. <c>requested_at_utc</c> is the database's <c>now()</c>, not the request's own stamp.
    /// First, in the same transaction, the profile's stale rows are swept (see <see cref="AnyUnfinishedAsync"/>). A second
    /// unfinished request for the profile is <c>Cosem.RequestInProgress</c>.
    /// </summary>
    Task<ErrorOr<CosemRequest>> QueueAsync(CosemRequest request, CosemLimits limits, CancellationToken cancellationToken);

    Task<CosemRequest?> FindByRunItemAsync(Guid runItemId, CancellationToken cancellationToken);

    Task<CosemRequest?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Moves the request from <paramref name="from"/> to <paramref name="to"/> when it is still in <paramref name="from"/>;
    /// a final status also stamps <c>completed_at_utc</c>. Notifies <c>dc_cosem_result</c> only when a row changed.
    /// </summary>
    Task<bool> TryTransitionAsync(
        Guid id, CosemRequestStatus from, CosemRequestStatus to, string? error, CancellationToken cancellationToken);

    /// <summary>
    /// Moves a claimed request to failed with <paramref name="error"/> when its claim, and the last sign of life its Connector
    /// gave it (a request sent through a gateway), are older than <paramref name="limit"/>, measured in SQL on the database's clock only, so no host clock is compared with a claim stamp. A claimed row with no
    /// <c>claimed_at_utc</c> is stamped <c>now()</c> on first sight and measured from there. Notifies <c>dc_cosem_result</c>
    /// only when the request failed; true then.
    /// </summary>
    Task<bool> TryFailSilentAsync(Guid id, TimeSpan limit, string error, CancellationToken cancellationToken);

    /// <summary>
    /// Moves a pending request to expired when it was queued, and last seen by a Connector that reaches its meter's gateway, more
    /// than <paramref name="limit"/> ago, measured in SQL on the database's clock. Its error says that the meter is not connected,
    /// or that its gateway is not, by the profile's link now. Notifies <c>dc_cosem_result</c> only when the request expired; true then.
    /// </summary>
    Task<bool> TryExpireUnclaimedAsync(Guid id, TimeSpan limit, CancellationToken cancellationToken);

    /// <summary>
    /// Whether the profile has a pending or claimed request, after sweeping the ones nobody finishes any more: a runner that
    /// waits for a row is the only other thing that ends it, and a run cancelled or recovered without its handler leaves it.
    /// Pending past <see cref="CosemLimits.Unclaimed"/> becomes expired ("not connected", as in
    /// <see cref="TryExpireUnclaimedAsync"/>); claimed past
    /// <see cref="CosemLimits.Silent"/> becomes failed ("the Connector stopped answering"). Both on the database's clock,
    /// each notifying <c>dc_cosem_result</c>.
    /// </summary>
    Task<bool> AnyUnfinishedAsync(DeviceProfileId profile, CosemLimits limits, CancellationToken cancellationToken);
}
