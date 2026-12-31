using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

/// <summary>The presence store of a loopback test's listener: it keeps every renewal it was given, failed ones included.</summary>
internal sealed class InMemoryDevicePresenceStore : IDevicePresenceStore
{
    private readonly List<(string Connector, IReadOnlyCollection<ConnectedDevice> Connected)> renewals = [];
    private readonly List<long> times = [];
    private readonly Lock gate = new();

    /// <summary>When true, a renewal fails, as with a database that is away.</summary>
    public bool Throws { get; set; }

    /// <summary>When true, a renewal never answers, not even to its token.</summary>
    public bool Hangs { get; set; }

    public IReadOnlyList<(string Connector, IReadOnlyCollection<ConnectedDevice> Connected)> Renewals
    {
        get
        {
            lock (gate)
            {
                return [.. renewals];
            }
        }
    }

    /// <summary>When each renewal came, as <see cref="Stopwatch"/> timestamps.</summary>
    public IReadOnlyList<long> Times
    {
        get
        {
            lock (gate)
            {
                return [.. times];
            }
        }
    }

    /// <summary>The devices of the last renewal; empty before any.</summary>
    [SuppressMessage("Performance", "CA1826:Do not use Enumerable methods on indexable collections", Justification = "The last one or none.")]
    public IReadOnlyCollection<ConnectedDevice> Last => Renewals.LastOrDefault().Connected ?? [];

    public Task RenewAsync(string connector, IReadOnlyCollection<ConnectedDevice> connected, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            renewals.Add((connector, connected));
            times.Add(Stopwatch.GetTimestamp());
        }

        if (Throws)
        {
            throw new InvalidOperationException("The presence store is down.");
        }

        return Hangs ? new TaskCompletionSource().Task : Task.CompletedTask;
    }
}
