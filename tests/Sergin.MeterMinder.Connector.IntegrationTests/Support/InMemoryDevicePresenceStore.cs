using System.Diagnostics.CodeAnalysis;
using Sergin.MeterMinder.Connector.Infrastructure.Dlms;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Support;

/// <summary>The presence store of a loopback test's listener: it keeps every renewal it was given, failed ones included.</summary>
internal sealed class InMemoryDevicePresenceStore : IDevicePresenceStore
{
    private readonly List<(string Connector, IReadOnlyCollection<ConnectedDevice> Connected)> renewals = [];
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

    /// <summary>The devices of the last renewal; empty before any.</summary>
    [SuppressMessage("Performance", "CA1826:Do not use Enumerable methods on indexable collections", Justification = "The last one or none.")]
    public IReadOnlyCollection<ConnectedDevice> Last => Renewals.LastOrDefault().Connected ?? [];

    public Task RenewAsync(string connector, IReadOnlyCollection<ConnectedDevice> connected, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            renewals.Add((connector, connected));
        }

        if (Throws)
        {
            throw new InvalidOperationException("The presence store is down.");
        }

        return Hangs ? new TaskCompletionSource().Task : Task.CompletedTask;
    }
}
