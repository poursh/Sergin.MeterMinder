using System.Collections.Concurrent;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// One lock per meter. Two associations on one socket break the meter's session, so the first-contact read and every
/// operator request to a meter take that meter's lock for the whole of their association.
/// </summary>
/// <remarks>
/// The semaphores are kept for the life of the process and never removed: the meter set is bounded, and removing one
/// could dispose a semaphore another caller still waits on.
/// </remarks>
public sealed class MeterSessions
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> locks = new(StringComparer.Ordinal);

    /// <summary>Waits for the meter's lock. Dispose the result to release it. A cancelled wait holds nothing.</summary>
    public async Task<IAsyncDisposable> EnterAsync(string logicalDeviceName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(logicalDeviceName);

        SemaphoreSlim gate = locks.GetOrAdd(logicalDeviceName, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        return new Releaser(gate);
    }

    private sealed class Releaser(SemaphoreSlim gate) : IAsyncDisposable
    {
        private int released;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref released, 1) == 0)
            {
                gate.Release();
            }

            return ValueTask.CompletedTask;
        }
    }
}
