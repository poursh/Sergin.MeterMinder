using Sergin.MeterMinder.Connector.Application.CosemRequests;

namespace Sergin.MeterMinder.Connector.Infrastructure.CosemRequests;

internal sealed class CosemResultSignal : ICosemResultSignal
{
    private readonly Lock gate = new();
    private Action<Guid>[] subscribers = [];

    public async Task WaitAsync(Guid id, TimeSpan max, CancellationToken cancellationToken)
    {
        var raised = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using IDisposable subscription = Subscribe(raisedId =>
        {
            if (raisedId == id)
            {
                raised.TrySetResult();
            }
        });

        try
        {
            await raised.Task.WaitAsync(max, cancellationToken);
        }
        catch (TimeoutException)
        {
            // No result in time: the caller reads the row and decides.
        }
    }

    public IDisposable Subscribe(Action<Guid> onResult)
    {
        ArgumentNullException.ThrowIfNull(onResult);

        lock (gate)
        {
            subscribers = [.. subscribers, onResult];
        }

        return new Subscription(this, onResult);
    }

    /// <summary>Called by the listener for each result notification. A failing subscriber does not stop the others.</summary>
    public void Raise(Guid id)
    {
        Action<Guid>[] current;
        lock (gate)
        {
            current = subscribers;
        }

        foreach (Action<Guid> subscriber in current)
        {
            try
            {
                subscriber(id);
            }
#pragma warning disable CA1031 // One subscriber's failure must not reach the others or the listener.
            catch (Exception)
#pragma warning restore CA1031
            {
                // Dropped on purpose: subscribers poll as well.
            }
        }
    }

    private void Remove(Action<Guid> onResult)
    {
        lock (gate)
        {
            subscribers = [.. subscribers.Where(s => s != onResult)];
        }
    }

    private sealed class Subscription(CosemResultSignal owner, Action<Guid> onResult) : IDisposable
    {
        public void Dispose() => owner.Remove(onResult);
    }
}
