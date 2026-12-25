namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>
/// The associations the meters behind this process's gateways held, for tests to look at: each from its first association
/// request to the answer to its release. One the client never released stays open until the meter's next one.
/// </summary>
internal sealed class GatewayAssociations(TimeProvider time)
{
    private const int ApduOffset = 8;
    private const byte AssociationRequest = 0x60;
    private const byte ReleaseRequest = 0x62;

    private readonly Dictionary<string, DateTimeOffset> open = new(StringComparer.Ordinal);
    private readonly List<Interval> closed = [];
    private readonly Lock gate = new();
    private int mostOpen;

    /// <summary>The most meters that ever held an association at the same time.</summary>
    public int MostOpen
    {
        get
        {
            lock (gate)
            {
                return mostOpen;
            }
        }
    }

    /// <summary>The released associations, in the order they were released.</summary>
    public IReadOnlyList<Interval> Closed
    {
        get
        {
            lock (gate)
            {
                return [.. closed];
            }
        }
    }

    /// <summary>The meters that hold an association now.</summary>
    public IReadOnlyCollection<string> Open
    {
        get
        {
            lock (gate)
            {
                return [.. open.Keys];
            }
        }
    }

    /// <summary>A meter's own wrapper frame arrived.</summary>
    public void Received(string meter, byte[] frame)
    {
        if (frame.Length <= ApduOffset || frame[ApduOffset] != AssociationRequest)
        {
            return;
        }

        lock (gate)
        {
            open.TryAdd(meter, time.GetUtcNow());
            mostOpen = Math.Max(mostOpen, open.Count);
        }
    }

    /// <summary>The meter's answer to <paramref name="frame"/> is about to be written.</summary>
    public void Answering(string meter, byte[] frame)
    {
        if (frame.Length <= ApduOffset || frame[ApduOffset] != ReleaseRequest)
        {
            return;
        }

        lock (gate)
        {
            if (open.Remove(meter, out DateTimeOffset from))
            {
                closed.Add(new Interval(meter, from, time.GetUtcNow()));
            }
        }
    }

    /// <summary>One association of one meter.</summary>
    internal sealed record Interval(string Meter, DateTimeOffset From, DateTimeOffset To);
}
