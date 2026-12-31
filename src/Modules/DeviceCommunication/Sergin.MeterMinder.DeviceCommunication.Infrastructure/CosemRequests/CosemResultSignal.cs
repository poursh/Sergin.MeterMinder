using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.CosemRequests;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;

/// <summary>
/// Each <see cref="Subscribe"/> is its own subscription, removed by its own identity: two pages subscribing the same
/// handler, or one handler subscribed twice, each keep theirs until they dispose it.
/// </summary>
internal sealed class CosemResultSignal : ICosemResultSignal
{
    private readonly Lock gate = new();
    private Subscription[] subscribers = [];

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

        var subscription = new Subscription(this, onResult);
        lock (gate)
        {
            subscribers = [.. subscribers, subscription];
        }

        return subscription;
    }

    /// <summary>Called by the listener for each result notification. A failing subscriber does not stop the others.</summary>
    public void Raise(Guid id)
    {
        Subscription[] current;
        lock (gate)
        {
            current = subscribers;
        }

        foreach (Subscription subscriber in current)
        {
            try
            {
                subscriber.Invoke(id);
            }
#pragma warning disable CA1031 // One subscriber's failure must not reach the others or the listener.
            catch (Exception)
#pragma warning restore CA1031
            {
                // Dropped on purpose: subscribers poll as well.
            }
        }
    }

    private void Remove(Subscription subscription)
    {
        lock (gate)
        {
            subscribers = [.. subscribers.Where(s => !ReferenceEquals(s, subscription))];
        }
    }

    /// <summary>
    /// One handler, with the execution context it was subscribed in, as <c>InProcessSubscriptions</c> keeps it. The
    /// listener raises on a worker thread in the host's default culture; a subscriber is a Blazor circuit in the viewer's.
    /// Called on the listener's context, the page's InvokeAsync, which runs inline when the circuit is idle, rendered the
    /// page in the host's culture, so the handler runs in the subscriber's context.
    /// </summary>
    private sealed class Subscription(CosemResultSignal owner, Action<Guid> onResult) : IDisposable
    {
        private readonly ExecutionContext? context = ExecutionContext.Capture();

        public void Invoke(Guid id)
        {
            if (context is null)
            {
                // Flow was suppressed when subscribing: there is no context to restore.
                onResult(id);
                return;
            }

            ExecutionContext.Run(context, _ => onResult(id), null);
        }

        public void Dispose() => owner.Remove(this);
    }
}
