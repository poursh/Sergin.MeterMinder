using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using ErrorOr;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceSimulator;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The whole automatic discovery, on the database: a simulated meter dials a listener that reads its profiles and stores its
/// object list in <c>dc</c>, and the state the device profile list shows is the SQL one. The firmware's list is the one
/// <c>dev-seed.sql</c> seeds. Every test plays one meter of its own.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed partial class AutomaticDiscoverStateTests(SerginWebApiFactory<Program> factory)
{
    private const string SeededFirmware = "1.0.0";
    private const string AuthenticationKeyHex = "D0D1D2D3D4D5D6D7D8D9DADBDCDDDEDF";
    private const string EncryptionKeyHex = "000102030405060708090A0B0C0D0E0F";
    private const string MasterKeyHex = "00112233445566778899AABBCCDDEEFF";

    private static readonly TimeSpan wait = TimeSpan.FromSeconds(30);

    private readonly DeviceProfileCommandTests commands = new(factory);

    private IServiceProvider Services => factory.Services;

    [Fact]
    public async Task First_connection_ends_in_Matches()
    {
        await using Meter meter = await StartAsync();

        await meter.PlayAsync(SeededFirmware, mismatch: false);
        ReadRecord record = await meter.WaitForReadAsync(after: null);

        Assert.Equal(SeededFirmware, record.ReadFirmware);
        Assert.True(record.ObjectCount > 25);
        Assert.Equal(ObjectListState.Matches, await StateAsync(meter));
    }

    [Fact]
    public async Task Mismatching_meter_ends_in_Differs()
    {
        await using Meter meter = await StartAsync();

        await meter.PlayAsync(SeededFirmware, mismatch: true);
        await meter.WaitForReadAsync(after: null);

        Assert.Equal(ObjectListState.Differs, await StateAsync(meter));
    }

    [Fact]
    public async Task Second_connection_reads_the_list_once()
    {
        await using Meter meter = await StartAsync();
        await meter.PlayAsync(SeededFirmware, mismatch: false);
        ReadRecord first = await meter.WaitForReadAsync(after: null);

        // The meter hangs up and dials in again under the same firmware: the listener reads the firmware, finds nothing due.
        await meter.StopFleetAsync();
        DateTime reportedBefore = await meter.ReportedAtAsync();
        await meter.PlayAsync(SeededFirmware, mismatch: false);
        await meter.WaitForFirmwareReportAfterAsync(reportedBefore);
        await Task.Delay(TimeSpan.FromSeconds(2));

        Assert.Equal(first, await meter.RecordAsync());
        Assert.Equal(ObjectListState.Matches, await StateAsync(meter));
    }

    [Fact]
    public async Task Changed_firmware_reads_again()
    {
        await using Meter meter = await StartAsync();
        await meter.PlayAsync(SeededFirmware, mismatch: false);
        ReadRecord first = await meter.WaitForReadAsync(after: null);

        await meter.StopFleetAsync();
        await meter.PlayAsync("1.1.0", mismatch: false);
        ReadRecord second = await meter.WaitForReadAsync(after: first.ReadAtUtc);

        Assert.Equal("1.1.0", second.ReadFirmware);
        Assert.True(second.ReadAtUtc > first.ReadAtUtc);
    }

    // ---- setup --------------------------------------------------------------------------------------------------------------

    private async Task<ObjectListState> StateAsync(Meter meter)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<ListQueryResponse<GetDeviceProfileListItem>> listed = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendAsync(
            new GetDeviceProfileListQueryCommand(Paggination.Create(50, 1), new Term(meter.DeviceText), null));
        Assert.False(listed.IsError, listed.IsError ? listed.FirstError.Description : string.Empty);

        return Assert.Single(listed.Value.Data).ObjectListState;
    }

    /// <summary>A model with a 1.0.0 firmware whose list is the seeded one, a device on it expecting it, and the device's profile ready to be read.</summary>
    private async Task<Meter> StartAsync()
    {
        string name = $"SRG00107{RandomNumberGeneratorInt():D8}";
        string text = $"device-{Guid.CreateVersion7()}";
        Guid profile;
        var firmware = Guid.CreateVersion7();
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
            (_, _, Guid model, _) = await DeviceProfileCommandTests.CreateNamedModelAsync(dispatcher);
            Guid device = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, text);
            profile = (await commands.WaitForLiveProfileAsync(device)).Id.Value;

            ErrorOr<CreateConnectionProfileCommandResponse> connection = await dispatcher.SendAsync(new CreateConnectionProfileCommand(
                new ConnectionProfileName($"profile-{Guid.CreateVersion7()}"), new ClientSap(1), new ClientSystemTitle("SRGHES01"),
                new SecurityPolicy(3), new TimeoutSeconds(10), new MaxPduSize(1024), IsDefault: false));
            Assert.False(connection.IsError, connection.IsError ? connection.FirstError.Description : string.Empty);

            IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
            DeviceProfile open = (await profiles.GetAsync(new DeviceProfileId(profile)))!;
            var logicalName = new LogicalDeviceName(name);
            open.Rename(logicalName);
            open.UseConnectionProfile(new ConnectionProfileId(connection.Value.Id));
            open.EnterSystemTitle(Fid2Standard.Derive(logicalName));
            open.SetKeys(Key(EncryptionKeyHex), Key(AuthenticationKeyHex), Key(MasterKeyHex), model: null);
            await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
            Assert.Equal(DeviceProfileStatus.Ready, (await profiles.GetAsync(new DeviceProfileId(profile)))!.Status);

            await ExecuteAsync(
                "INSERT INTO dc.firmware_version (firmware_version_id, device_model_id, version, source_occurred_at_utc) VALUES (@firmware, @model, @version, now());",
                new { firmware, model, version = SeededFirmware });
            await ExecuteAsync(
                "INSERT INTO dc.firmware_object_list (firmware_version_id, source, created_at_utc, created_by, row_version) VALUES (@firmware, 'Manual', now(), gen_random_uuid(), gen_random_uuid());",
                new { firmware });
            foreach (CosemObjectRow row in SeededRows())
            {
                await ExecuteAsync(
                    "INSERT INTO dc.firmware_cosem_object (firmware_version_id, class_id, obis, version, created_at_utc, created_by) VALUES (@firmware, @classId, @obis, @version, now(), gen_random_uuid());",
                    new { firmware, classId = (int)row.ClassId, obis = row.Obis, version = (short)row.Version });
            }

            await ExecuteAsync("UPDATE dc.device_profile SET expected_firmware_id = @firmware WHERE id = @profile;", new { firmware, profile });
        }

        return await Meter.OpenAsync(this, name, text, profile);
    }

    private static int RandomNumberGeneratorInt() => System.Security.Cryptography.RandomNumberGenerator.GetInt32(10_000_000, 100_000_000);

    private static DeviceKey Key(string hex) => new(Convert.FromHexString(hex));

    private async Task ExecuteAsync(string sql, object parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await Dapper.SqlMapper.ExecuteAsync(connection, sql, parameters);
    }

    private async Task<T?> QueryOneAsync<T>(string sql, object parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return await Dapper.SqlMapper.QuerySingleOrDefaultAsync<T>(connection, sql, parameters);
    }

    /// <summary>The rows <c>dev-seed.sql</c> writes between its markers: the firmware list of the simulator's meters.</summary>
    private static CosemObjectRow[] SeededRows()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(Path.Combine(directory, "docker-compose", ".files", "seed", "dev-seed.sql")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        Assert.NotNull(directory);
        string seed = File.ReadAllText(Path.Combine(directory, "docker-compose", ".files", "seed", "dev-seed.sql"));
        int begin = seed.IndexOf("-- firmware-objects:begin", StringComparison.Ordinal);
        int end = seed.IndexOf("-- firmware-objects:end", StringComparison.Ordinal);
        Assert.True(begin >= 0 && end > begin, "dev-seed.sql has no firmware-objects block.");

        return
        [
            .. RowPattern().Matches(seed[begin..end]).Select(m => new CosemObjectRow(
                ushort.Parse(m.Groups["class"].Value, CultureInfo.InvariantCulture),
                m.Groups["obis"].Value,
                byte.Parse(m.Groups["version"].Value, CultureInfo.InvariantCulture))),
        ];
    }

    [GeneratedRegex(@"\(\s*(?<class>\d+)\s*,\s*'(?<obis>[^']+)'\s*,\s*(?<version>\d+)\s*\)")]
    private static partial Regex RowPattern();

    private sealed record ReadRecord(DateTime? ReadAtUtc, int? ObjectCount, string? ReadFirmware);

    /// <summary>One simulated meter and the listener it dials, on a free loopback port.</summary>
    private sealed class Meter : IAsyncDisposable
    {
        private readonly AutomaticDiscoverStateTests test;
        private readonly IHost listener;
        private readonly int port;
        private readonly string stateFile = Path.Combine(Directory.CreateTempSubdirectory("discover-").FullName, "state.json");
        private readonly uint serial;
        private IHost? fleet;

        private Meter(AutomaticDiscoverStateTests test, string name, string deviceText, Guid profile, IHost listener, int port)
        {
            this.test = test;
            Name = name;
            DeviceText = deviceText;
            Profile = profile;
            this.listener = listener;
            this.port = port;
            serial = uint.Parse(name[^8..], CultureInfo.InvariantCulture);
        }

        public string Name { get; }

        public string DeviceText { get; }

        public Guid Profile { get; }

        public static async Task<Meter> OpenAsync(AutomaticDiscoverStateTests test, string name, string deviceText, Guid profile)
        {
            using var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();

            HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Sergin:Connector:Port"] = port.ToString(CultureInfo.InvariantCulture),
                ["Sergin:Connector:IdentificationTimeoutSeconds"] = "5",
                ["Sergin:Connector:ReceiveTimeoutSeconds"] = "10",
                ["Sergin:ConnectionStrings:Database"] = Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database"),
            });
            builder.Services.AddSingleton<IDeviceDirectory>(_ => new EfDeviceDirectory(
                test.Services.GetRequiredService<IServiceScopeFactory>(),
                TestStandards.Registry,
                Options.Create(new ConnectorListenerOptions()),
                NullLogger<EfDeviceDirectory>.Instance));
            builder.Services.AddSingleton(TestStandards.Registry);
            builder.Services.AddSingleton(test.Services.GetRequiredService<ICosemValueProtector>());
            builder.AddConnectorListener();
            IHost listener = builder.Build();
            await listener.StartAsync();

            return new Meter(test, name, deviceText, profile, listener, port);
        }

        /// <summary>Dials the listener with this meter, reporting <paramref name="firmware"/>; <paramref name="mismatch"/> gives it a different object list.</summary>
        public async Task PlayAsync(string firmware, bool mismatch)
        {
            HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Simulator:ConnectorHost"] = "127.0.0.1",
                ["Simulator:ConnectorPort"] = port.ToString(CultureInfo.InvariantCulture),
                ["Simulator:StartupSpreadSeconds"] = "0",
                ["Simulator:RedialDelaySeconds"] = "1",
                ["Simulator:StateFile"] = stateFile,
                ["Simulator:FirmwareVersion"] = firmware,
                ["Simulator:ObjectListMismatchShare"] = mismatch ? "1" : "0",
                ["Simulator:Security:AuthenticationKey"] = AuthenticationKeyHex,
                ["Simulator:Security:EncryptionKey"] = EncryptionKeyHex,
                ["Simulator:Security:MasterKey"] = MasterKeyHex,
                ["Simulator:Meters:Count"] = "1",
                ["Simulator:Meters:FirstSerial"] = serial.ToString(CultureInfo.InvariantCulture),
            });
            builder.Services.AddDeviceSimulator(builder.Configuration.GetSection("Simulator"));
            fleet = builder.Build();
            await fleet.StartAsync();
        }

        public async Task StopFleetAsync()
        {
            if (fleet is not null)
            {
                await fleet.StopAsync();
                fleet.Dispose();
                fleet = null;
            }
        }

        public Task<ReadRecord?> RecordAsync() => test.QueryOneAsync<ReadRecord>(
            "SELECT read_at_utc AS ReadAtUtc, object_count AS ObjectCount, firmware AS ReadFirmware FROM dc.device_object_list_read WHERE device_profile_id = @profile;",
            new { profile = Profile });

        public async Task<DateTime> ReportedAtAsync()
            => await test.QueryOneAsync<DateTime?>("SELECT reported_firmware_at_utc FROM dc.device_profile WHERE id = @profile;", new { profile = Profile })
                ?? DateTime.MinValue;

        /// <summary>Waits for a stored list newer than <paramref name="after"/>.</summary>
        public async Task<ReadRecord> WaitForReadAsync(DateTime? after)
        {
            DateTime deadline = DateTime.UtcNow + wait;
            while (true)
            {
                ReadRecord? record = await RecordAsync();
                if (record?.ReadAtUtc is { } readAt && (after is null || readAt > after))
                {
                    return record;
                }

                Assert.True(DateTime.UtcNow < deadline, "The meter's object list was not stored in time.");
                await Task.Delay(TimeSpan.FromMilliseconds(200));
            }
        }

        /// <summary>Waits until the meter has reported its firmware on a connection newer than <paramref name="before"/>.</summary>
        public async Task WaitForFirmwareReportAfterAsync(DateTime before)
        {
            DateTime deadline = DateTime.UtcNow + wait;
            while (await ReportedAtAsync() <= before)
            {
                Assert.True(DateTime.UtcNow < deadline, "The meter did not report its firmware again in time.");
                await Task.Delay(TimeSpan.FromMilliseconds(200));
            }
        }

        public async ValueTask DisposeAsync()
        {
            await StopFleetAsync();
            await listener.StopAsync();
            listener.Dispose();
            Directory.Delete(Path.GetDirectoryName(stateFile)!, recursive: true);
        }
    }
}
