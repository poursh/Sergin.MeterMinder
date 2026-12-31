namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// How many associations one connection of a gateway may still serve at once. One per open gateway connection: a new connection
/// of the same gateway gets a new one, so what still runs on the old connection takes nothing from it.
/// </summary>
internal sealed class GatewaySlots(int capacity)
{
    private int taken;

    public int Free => capacity - Volatile.Read(ref taken);

    /// <summary>One slot, or null when none is free. Dispose the result to return it; only the first dispose counts.</summary>
    public IDisposable? TryTake()
    {
        int seen = Volatile.Read(ref taken);
        while (seen < capacity)
        {
            int before = Interlocked.CompareExchange(ref taken, seen + 1, seen);
            if (before == seen)
            {
                return new Slot(this);
            }

            seen = before;
        }

        return null;
    }

    private sealed class Slot(GatewaySlots owner) : IDisposable
    {
        private GatewaySlots? owner = owner;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref owner, null) is { } slots)
            {
                Interlocked.Decrement(ref slots.taken);
            }
        }
    }
}
