using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

/// <summary>
/// The object-list store of a loopback test's listener, in memory. <see cref="DueFirmware"/> is null unless a test sets it, so
/// the other loopback tests send no object-list read.
/// </summary>
internal sealed class InMemoryObjectListStore : IObjectListStore
{
    private readonly List<(Guid ProfileId, string ResultXml, DateTime ConnectedAtUtc, DateTime ReadAtUtc)> stored = [];
    private readonly List<(Guid ProfileId, string Firmware, DateTime FailedAtUtc)> failures = [];
    private readonly Lock gate = new();
    private int dueAsked;

    /// <summary>The firmware <see cref="FindDueAsync"/> answers; null means none is due.</summary>
    public string? DueFirmware { get; set; }

    /// <summary>What <see cref="StoreAsync"/> answers; false stands for a malformed answer, which stores nothing.</summary>
    public bool StoreSucceeds { get; set; } = true;

    /// <summary>When true, <see cref="StoreAsync"/> throws, as a database that went away does.</summary>
    public bool StoreThrows { get; set; }

    /// <summary>How many times the listener asked whether a read is due.</summary>
    public int DueAsked
    {
        get
        {
            lock (gate)
            {
                return dueAsked;
            }
        }
    }

    public IReadOnlyList<(Guid ProfileId, string ResultXml, DateTime ConnectedAtUtc, DateTime ReadAtUtc)> Stored
    {
        get
        {
            lock (gate)
            {
                return [.. stored];
            }
        }
    }

    public IReadOnlyList<(Guid ProfileId, string Firmware, DateTime FailedAtUtc)> Failures
    {
        get
        {
            lock (gate)
            {
                return [.. failures];
            }
        }
    }

    public Task<string?> FindDueAsync(Guid profileId, DateTime connectedAtUtc, DateTime utcNow, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            dueAsked++;
        }

        return Task.FromResult(DueFirmware);
    }

    public Task<bool> StoreAsync(Guid profileId, string resultXml, DateTime connectedAtUtc, DateTime readAtUtc, CancellationToken cancellationToken)
    {
        if (StoreThrows)
        {
            throw new InvalidOperationException("The object list store is down.");
        }

        if (!StoreSucceeds)
        {
            return Task.FromResult(false);
        }

        lock (gate)
        {
            stored.Add((profileId, resultXml, connectedAtUtc, readAtUtc));
        }

        return Task.FromResult(true);
    }

    public Task RecordFailureAsync(Guid profileId, string firmware, DateTime failedAtUtc, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            failures.Add((profileId, firmware, failedAtUtc));
        }

        return Task.CompletedTask;
    }
}
