using System.Text;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

/// <summary>
/// The device profiles a loopback test's listener reads, in memory, so these tests need no database. It outlives a Connector
/// restart when the test keeps the instance, as the <c>dc</c> tables do.
/// </summary>
internal sealed class InMemoryDeviceDirectory : IDeviceDirectory
{
    private readonly Dictionary<string, Entry> byName = new(StringComparer.Ordinal);
    private readonly List<(Guid ProfileId, DeviceReading Reading)> reads = [];
    private readonly List<(Guid ProfileId, string Raw, DateTimeOffset ReadAtUtc)> firmwares = [];
    private readonly Dictionary<Guid, DateTimeOffset> lastReads = [];
    private readonly List<Guid> lookups = [];
    private readonly Lock gate = new();
    private int checks;

    /// <summary>How many times a gateway's due meters were listed.</summary>
    public int Checks => Volatile.Read(ref checks);

    /// <summary>When true, a read cannot be recorded, as with a database that went away.</summary>
    public bool RecordThrows { get; set; }

    /// <summary>When true, how a device is reached cannot be read, as with a database that went away.</summary>
    public bool LinkThrows { get; set; }

    /// <summary>How many times the endpoint of this device was looked up by its profile: once for each read or request behind a gateway.</summary>
    public int LookupsOf(string logicalDeviceName)
    {
        lock (gate)
        {
            return lookups.Count(id => id == byName[logicalDeviceName].Endpoint.ProfileId);
        }
    }

    /// <summary>Makes this device last read that long ago.</summary>
    public void SetLastRead(string logicalDeviceName, TimeSpan ago)
    {
        lock (gate)
        {
            lastReads[byName[logicalDeviceName].Endpoint.ProfileId] = DateTimeOffset.UtcNow - ago;
        }
    }

    public IReadOnlyCollection<(Guid ProfileId, DeviceReading Reading)> Reads
    {
        get
        {
            lock (gate)
            {
                return [.. reads];
            }
        }
    }

    /// <summary>The firmware texts the listener recorded, as the meter answered them.</summary>
    public IReadOnlyCollection<(Guid ProfileId, string Raw, DateTimeOffset ReadAtUtc)> Firmwares
    {
        get
        {
            lock (gate)
            {
                return [.. firmwares];
            }
        }
    }

    /// <summary>A Ready profile with the FID2 test keys, unless others are given.</summary>
    public Guid AddReady(string logicalDeviceName, string encryptionKeyHex = TestKeys.EncryptionKeyHex, string authenticationKeyHex = TestKeys.AuthenticationKeyHex, ushort maxPduSize = 1024)
        => Add(logicalDeviceName, Status.Ready, encryptionKeyHex, authenticationKeyHex, maxPduSize);

    /// <summary>A Ready profile of the Generic standard: any name, and the system title someone entered. It has the FID2 test keys.</summary>
    public Guid AddReadyGeneric(string logicalDeviceName, byte[] systemTitle)
        => Add(logicalDeviceName, Status.Ready, TestKeys.EncryptionKeyHex, TestKeys.AuthenticationKeyHex, maxPduSize: 1024, systemTitle: systemTitle);

    /// <summary>A Ready gateway (DCU).</summary>
    public Guid AddGateway(string logicalDeviceName, int maxParallel = 1)
        => Add(logicalDeviceName, Status.Ready, TestKeys.EncryptionKeyHex, TestKeys.AuthenticationKeyHex, 1024, isGateway: true, maxParallel);

    /// <summary>
    /// A meter registered under a gateway, at its address there; <paramref name="ready"/> false leaves it Pending. A name already
    /// here keeps its profile, as a registration does. An empty <paramref name="gatewayName"/> is a gateway with no profile.
    /// </summary>
    public Guid AddBehindGateway(string logicalDeviceName, string gatewayName, byte[] physicalAddress, bool ready = true)
        => Add(
            logicalDeviceName, ready ? Status.Ready : Status.Pending, TestKeys.EncryptionKeyHex, TestKeys.AuthenticationKeyHex, 1024,
            route: new GatewayRoute(gatewayName, 0, physicalAddress));

    /// <summary>How long the Connector waits for each answer of this device, from its next request on.</summary>
    public void SetResponseTimeout(string logicalDeviceName, TimeSpan timeout)
    {
        lock (gate)
        {
            Change(logicalDeviceName, endpoint => endpoint with { ResponseTimeout = timeout });
        }
    }

    /// <summary>The largest APDU this device takes, from its next request on.</summary>
    public void SetMaxPduSize(string logicalDeviceName, ushort size)
    {
        lock (gate)
        {
            Change(logicalDeviceName, endpoint => endpoint with { MaxPduSize = size });
        }
    }

    /// <summary>The time zone of this device's connection profile, from its next request on.</summary>
    public void SetClockTimeZone(string logicalDeviceName, string? zone)
    {
        lock (gate)
        {
            Change(logicalDeviceName, endpoint => endpoint with { ClockTimeZone = zone });
        }
    }

    /// <summary>A Goldcard DCU, which signs in with this password; <paramref name="ready"/> false leaves it Pending.</summary>
    public Guid AddGoldcardGateway(string name, string password, bool ready = true)
        => AddGoldcard(name, password, ready, isGateway: true, route: null);

    /// <summary>A Ready meter under a Goldcard DCU that is here already: its endpoint signs in with the DCU's password.</summary>
    public Guid AddBehindGoldcard(string name, string gatewayName, byte[] address)
    {
        string password;
        lock (gate)
        {
            password = Encoding.ASCII.GetString(byName[gatewayName].Endpoint.Password!);
        }

        return AddGoldcard(name, password, ready: true, isGateway: false, new GatewayRoute(gatewayName, 0, address));
    }

    /// <summary>Corrects the password of a Goldcard DCU, and so of the endpoints of its meters.</summary>
    public void SetPassword(string name, string password)
    {
        lock (gate)
        {
            string[] signedInWithIt = [.. byName.Where(pair => pair.Key == name || pair.Value.Endpoint.Route?.GatewayName == name).Select(pair => pair.Key)];
            foreach (string device in signedInWithIt)
            {
                Change(device, endpoint => endpoint with { Password = Encoding.ASCII.GetBytes(password) });
            }
        }
    }

    private void Change(string logicalDeviceName, Func<DeviceEndpoint, DeviceEndpoint> change)
    {
        Entry entry = byName[logicalDeviceName];
        byName[logicalDeviceName] = new Entry(entry.SystemTitle, change(entry.Endpoint), entry.Status)
        {
            HighestPushCounter = entry.HighestPushCounter,
        };
    }

    /// <summary>The profile with this name and the gateway it is under; null when there is none.</summary>
    public (Guid ProfileId, string? GatewayName)? LinkOf(string logicalDeviceName)
    {
        lock (gate)
        {
            return byName.TryGetValue(logicalDeviceName, out Entry? entry)
                ? (entry.Endpoint.ProfileId, entry.Endpoint.Route?.GatewayName)
                : null;
        }
    }

    public Guid AddPending(string logicalDeviceName) => Add(logicalDeviceName, Status.Pending, TestKeys.EncryptionKeyHex, TestKeys.AuthenticationKeyHex, 1024);

    /// <summary>A Ready profile whose keys cannot be unprotected: the lookup answers null, as <c>EfDeviceDirectory</c> does.</summary>
    public Guid AddUnreadable(string logicalDeviceName) => Add(logicalDeviceName, Status.Unreadable, TestKeys.EncryptionKeyHex, TestKeys.AuthenticationKeyHex, 1024);

    /// <summary>The profile's highest accepted push counter; null until one is accepted.</summary>
    public uint? HighestPushCounter(string logicalDeviceName)
    {
        lock (gate)
        {
            return byName[logicalDeviceName].HighestPushCounter;
        }
    }

    public Task<DeviceEndpoint?> FindReadyAsync(byte[] systemTitle, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            Entry? entry = byName.Values.SingleOrDefault(e => e.SystemTitle.AsSpan().SequenceEqual(systemTitle));
            return Task.FromResult(entry is { Status: Status.Ready } ? entry.Endpoint : null);
        }
    }

    public Task<DeviceEndpoint?> FindReadyByNameAsync(string logicalDeviceName, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            return Task.FromResult(
                byName.TryGetValue(logicalDeviceName, out Entry? entry) && entry is { Status: Status.Ready, Endpoint: { Password: not null, Route: null } }
                    ? entry.Endpoint
                    : null);
        }
    }

    public Task<DeviceEndpoint?> FindByProfileAsync(Guid profileId, CancellationToken cancellationToken)
    {
        ThrowIfLinkUnreadable();

        lock (gate)
        {
            lookups.Add(profileId);
            Entry? entry = byName.Values.SingleOrDefault(e => e.Endpoint.ProfileId == profileId);
            return Task.FromResult(entry is { Status: Status.Ready } ? entry.Endpoint : null);
        }
    }

    public Task<bool> IsBehindGatewayAsync(byte[] systemTitle, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            return Task.FromResult(byName.Values.Any(e => e.Endpoint.Route is not null && e.SystemTitle.AsSpan().SequenceEqual(systemTitle)));
        }
    }

    public Task<bool> IsBehindGatewayAsync(Guid profileId, CancellationToken cancellationToken)
    {
        ThrowIfLinkUnreadable();

        lock (gate)
        {
            return Task.FromResult(byName.Values.Any(e => e.Endpoint.Route is not null && e.Endpoint.ProfileId == profileId));
        }
    }

    public Task<bool> TryAcceptPushCounterAsync(Guid profileId, uint counter, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            Entry entry = byName.Values.Single(e => e.Endpoint.ProfileId == profileId);
            if (entry.HighestPushCounter is { } highest && counter <= highest)
            {
                return Task.FromResult(false);
            }

            entry.HighestPushCounter = counter;
            return Task.FromResult(true);
        }
    }

    public Task<IReadOnlyList<GatewayMeterToRead>> ListMetersToReadAsync(Guid gatewayProfileId, TimeSpan age, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            Interlocked.Increment(ref checks);
            string gatewayName = byName.Values.Single(e => e.Endpoint.ProfileId == gatewayProfileId).Endpoint.LogicalDeviceName;
            DateTimeOffset before = DateTimeOffset.UtcNow - age;

            return Task.FromResult<IReadOnlyList<GatewayMeterToRead>>(
            [
                .. byName.Values
                    .Where(e => e.Status == Status.Ready && e.Endpoint.Route?.GatewayName == gatewayName)
                    .Select(e => (e.Endpoint, LastRead: lastReads.GetValueOrDefault(e.Endpoint.ProfileId, DateTimeOffset.MinValue)))
                    .Where(meter => meter.LastRead < before)
                    .OrderBy(meter => meter.LastRead).ThenBy(meter => meter.Endpoint.ProfileId)
                    .Select(meter => new GatewayMeterToRead(
                        meter.Endpoint.ProfileId, meter.Endpoint.LogicalDeviceName, meter.Endpoint.Route!.NetworkId, meter.Endpoint.Route.PhysicalAddress)),
            ]);
        }
    }

    public Task RecordReadAsync(Guid profileId, DeviceReading reading, CancellationToken cancellationToken)
    {
        if (RecordThrows)
        {
            throw new InvalidOperationException("The database is down.");
        }

        lock (gate)
        {
            reads.Add((profileId, reading));
            lastReads[profileId] = reading.ReadAtUtc;
        }

        return Task.CompletedTask;
    }

    public Task RecordFirmwareAsync(Guid profileId, string raw, DateTimeOffset readAtUtc, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            firmwares.Add((profileId, raw, readAtUtc));
        }

        return Task.CompletedTask;
    }

    private void ThrowIfLinkUnreadable()
    {
        if (LinkThrows)
        {
            throw new InvalidOperationException("The database is down.");
        }
    }

    private Guid Add(
        string logicalDeviceName, Status status, string encryptionKeyHex, string authenticationKeyHex, ushort maxPduSize,
        bool isGateway = false, int maxParallel = 1, GatewayRoute? route = null, byte[]? systemTitle = null)
    {
        var endpoint = new DeviceEndpoint(
            Guid.CreateVersion7(), logicalDeviceName, Convert.FromHexString(encryptionKeyHex), Convert.FromHexString(authenticationKeyHex),
            ClientSap: 1, TestKeys.HesSystemTitle, SecurityPolicy: 3, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), MaxPduSize: maxPduSize,
            FirmwareObis: "1-0:0.2.0.255", isGateway, maxParallel, route);

        return Store(endpoint, systemTitle ?? Fid2Standard.Derive(new LogicalDeviceName(logicalDeviceName)).Value, status);
    }

    // Without a system title: no push finds it.
    private Guid AddGoldcard(string name, string password, bool ready, bool isGateway, GatewayRoute? route)
        => Store(
            new DeviceEndpoint(
                Guid.CreateVersion7(), name, EncryptionKey: [], AuthenticationKey: [], ClientSap: 1, TestKeys.HesSystemTitle, SecurityPolicy: 0,
                TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), MaxPduSize: 1024, FirmwareObis: isGateway ? "0-0:96.1.9.255" : "1-0:0.2.0.255",
                isGateway, MaxParallelAssociations: 1, route, Encoding.ASCII.GetBytes(password)),
            systemTitle: [],
            ready ? Status.Ready : Status.Pending);

    private Guid Store(DeviceEndpoint endpoint, byte[] systemTitle, Status status)
    {
        string logicalDeviceName = endpoint.LogicalDeviceName;
        lock (gate)
        {
            if (byName.TryGetValue(logicalDeviceName, out Entry? known))
            {
                endpoint = endpoint with { ProfileId = known.Endpoint.ProfileId };
            }

            byName[logicalDeviceName] = new Entry(systemTitle, endpoint, status);

            return endpoint.ProfileId;
        }
    }

    private enum Status
    {
        Pending,
        Ready,
        Unreadable,
    }

    private sealed class Entry(byte[] systemTitle, DeviceEndpoint endpoint, Status status)
    {
        public byte[] SystemTitle { get; } = systemTitle;

        public DeviceEndpoint Endpoint { get; } = endpoint;

        public Status Status { get; } = status;

        public uint? HighestPushCounter { get; set; }
    }
}
