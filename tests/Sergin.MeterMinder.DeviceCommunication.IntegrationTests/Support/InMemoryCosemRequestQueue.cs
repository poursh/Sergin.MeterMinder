using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

/// <summary>
/// The COSEM request rows a loopback test's worker claims, in memory, with the SQL queue's rules: claims only pending rows of
/// the listed names that are under no gateway, and up to a gateway's free slots of its meters' and its own, oldest first; start, complete and release only a row still claimed by the caller. Registered before <c>AddConnectorListener</c>,
/// so it replaces the SQL queue. The links are those of <paramref name="directory"/>; without one every device is direct.
/// </summary>
internal sealed class InMemoryCosemRequestQueue(InMemoryDeviceDirectory? directory = null) : ICosemRequestQueue, IDisposable
{
    private readonly List<Row> rows = [];
    private readonly List<Guid> completions = [];
    private readonly List<Touch> touches = [];
    private readonly Lock gate = new();
    private readonly SemaphoreSlim work = new(0, 1);
    private int releases;

    public enum Status
    {
        Pending,
        Claimed,
        Succeeded,
        Failed,
    }

    /// <summary>When true, nothing can be claimed, as with a database that went away.</summary>
    public bool ClaimThrows { get; set; }

    /// <summary>How many times a claimed row was handed back.</summary>
    public int Releases => Volatile.Read(ref releases);

    /// <summary>The ids in the order they were completed.</summary>
    public IReadOnlyList<Guid> Completions
    {
        get
        {
            lock (gate)
            {
                return [.. completions];
            }
        }
    }

    /// <summary>Every sign of life the worker gave.</summary>
    public IReadOnlyList<Touch> Touches
    {
        get
        {
            lock (gate)
            {
                return [.. touches];
            }
        }
    }

    public Guid Add(
        string logicalDeviceName,
        CosemOperation operation,
        ushort classId,
        string obis,
        byte index,
        string? valueXml = null,
        byte? accessSelector = null,
        string? accessXml = null,
        bool valueIsProtected = false,
        string? standard = null)
    {
        var id = Guid.CreateVersion7();
        lock (gate)
        {
            rows.Add(new Row(new CosemWork(id, directory?.LinkOf(logicalDeviceName)?.ProfileId ?? Guid.CreateVersion7(), logicalDeviceName, operation, classId, obis, index, valueXml, accessSelector, accessXml, ValueIsProtected: valueIsProtected, Standard: standard)));
        }

        Wake();
        return id;
    }

    /// <summary>What the task side does to a silent claim: <c>claimed → failed</c>, as if the runner gave up on it.</summary>
    public void FailAsSilent(Guid id, string error)
    {
        lock (gate)
        {
            Row row = rows.Single(r => r.Work.Id == id);
            Assert.Equal(Status.Claimed, row.Status);
            row.Status = Status.Failed;
            row.Error = error;
        }
    }

    public RowState Get(Guid id)
    {
        lock (gate)
        {
            Row row = rows.Single(r => r.Work.Id == id);
            return new RowState(row.Status, row.ResultCode, row.ResultXml, row.Error, row.Claims);
        }
    }

    /// <summary>Polls until the row has <paramref name="status"/>; fails the test when it never does.</summary>
    public async Task<RowState> WaitForAsync(Guid id, Func<Status, bool> status, TimeSpan timeout)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow + timeout;
        while (true)
        {
            RowState state = Get(id);
            if (status(state.Status))
            {
                return state;
            }

            if (DateTimeOffset.UtcNow > deadline)
            {
                Assert.Fail($"Request {id} is {state.Status} after {timeout}.");
            }

            await Task.Delay(50);
        }
    }

    public Task<RowState> WaitForFinalAsync(Guid id, TimeSpan timeout)
        => WaitForAsync(id, s => s is Status.Succeeded or Status.Failed, timeout);

    public Task<IReadOnlyList<CosemWork>> ClaimAsync(
        IReadOnlyCollection<string> directNames, IReadOnlyCollection<GatewayCapacity> gateways, string claimedBy, int max, CancellationToken cancellationToken)
    {
        if (ClaimThrows)
        {
            throw new InvalidOperationException("The database is down.");
        }

        lock (gate)
        {
            List<(Row Row, string? Gateway)> picked =
            [
                .. rows.Where(r => r.Status == Status.Pending && GatewayOf(r) is null && directNames.Contains(r.Work.LogicalDeviceName))
                    .Take(max).Select(r => (r, (string?)null)),
            ];
            foreach (GatewayCapacity gateway in gateways)
            {
                picked.AddRange(
                    rows.Where(r => r.Status == Status.Pending && (GatewayOf(r) ?? r.Work.LogicalDeviceName) == gateway.GatewayName)
                        .Take(gateway.FreeSlots).Select(r => (r, (string?)gateway.GatewayName)));
            }

            foreach ((Row row, _) in picked)
            {
                row.Status = Status.Claimed;
                row.ClaimedBy = claimedBy;
                row.Claims++;
            }

            return Task.FromResult<IReadOnlyList<CosemWork>>([.. picked.Select(p => p.Row.Work with { GatewayName = p.Gateway })]);
        }
    }

    public Task TouchAsync(IReadOnlyCollection<string> gatewayNames, IReadOnlyCollection<Guid> inFlight, string claimedBy, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            touches.Add(new Touch(gatewayNames, inFlight));
        }

        return Task.CompletedTask;
    }

    private string? GatewayOf(Row row) => directory?.LinkOf(row.Work.LogicalDeviceName)?.GatewayName;

    public Task<bool> StartAsync(Guid id, string claimedBy, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            Row row = rows.Single(r => r.Work.Id == id);
            return Task.FromResult(IsClaimedBy(row, claimedBy));
        }
    }

    public Task<bool> CompleteAsync(
        Guid id, string claimedBy, bool succeeded, string? resultCode, string? resultXml, string? error, DateTime connectedAtUtc, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            Row row = rows.Single(r => r.Work.Id == id);
            if (!IsClaimedBy(row, claimedBy))
            {
                return Task.FromResult(false);
            }

            row.Status = succeeded ? Status.Succeeded : Status.Failed;
            row.ResultCode = resultCode;
            row.ResultXml = resultXml;
            row.Error = error;
            completions.Add(id);
            return Task.FromResult(true);
        }
    }

    public Task<bool> ReleaseAsync(Guid id, string claimedBy, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            Row row = rows.Single(r => r.Work.Id == id);
            if (!IsClaimedBy(row, claimedBy))
            {
                return Task.FromResult(false);
            }

            row.Status = Status.Pending;
            row.ClaimedBy = null;
            Interlocked.Increment(ref releases);
            return Task.FromResult(true);
        }
    }

    public async Task WaitForWorkAsync(TimeSpan max, CancellationToken cancellationToken)
        => await work.WaitAsync(max, cancellationToken);

    public void Dispose() => work.Dispose();

    private static bool IsClaimedBy(Row row, string claimedBy)
        => row.Status == Status.Claimed && string.Equals(row.ClaimedBy, claimedBy, StringComparison.Ordinal);

    private void Wake()
    {
        try
        {
            work.Release();
        }
        catch (SemaphoreFullException)
        {
            // Already awake.
        }
    }

    public sealed record RowState(Status Status, string? ResultCode, string? ResultXml, string? Error, int Claims);

    public sealed record Touch(IReadOnlyCollection<string> GatewayNames, IReadOnlyCollection<Guid> InFlight);

    private sealed class Row(CosemWork work)
    {
        public CosemWork Work { get; } = work;

        public Status Status { get; set; } = Status.Pending;

        public string? ResultCode { get; set; }

        public string? ResultXml { get; set; }

        public string? Error { get; set; }

        public string? ClaimedBy { get; set; }

        public int Claims { get; set; }
    }
}
