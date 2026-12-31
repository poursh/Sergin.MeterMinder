namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.CosemRequests;

/// <summary>
/// Tells the task handler and the pages that a COSEM request reached a final status. A signal is only a wake-up: callers read
/// the row afterwards, and poll as well, because a signal raised before they listen is not kept.
/// </summary>
public interface ICosemResultSignal
{
    /// <summary>Returns on a signal for <paramref name="id"/> or after <paramref name="max"/>, whichever comes first. A timeout is not an error.</summary>
    Task WaitAsync(Guid id, TimeSpan max, CancellationToken cancellationToken);

    /// <summary>Calls <paramref name="onResult"/> with the id of every request that gets a result, until the subscription is disposed.</summary>
    IDisposable Subscribe(Action<Guid> onResult);
}
