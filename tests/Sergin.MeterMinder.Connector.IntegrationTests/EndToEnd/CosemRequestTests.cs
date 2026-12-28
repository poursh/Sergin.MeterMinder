using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Sergin.Dlms.Connections;
using Sergin.MeterMinder.Connector.Application.Contracts.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.MeterMinder.Connector.Integrations.Fid2;
using Sergin.MeterMinder.Connector.Infrastructure.CosemRequests;
using Sergin.MeterMinder.Connector.Infrastructure.Dlms;
using Sergin.MeterMinder.Connector.IntegrationTests.Support;
using static Sergin.MeterMinder.Connector.IntegrationTests.Support.InMemoryCosemRequestQueue;

namespace Sergin.MeterMinder.Connector.IntegrationTests.EndToEnd;

/// <summary>
/// The COSEM request worker against simulated meters: it claims a connected meter's requests, sends each in its own
/// association under the meter's lock, and writes back what the meter answered.
/// </summary>
public class CosemRequestTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);
    private static readonly string Meter = ConnectorAndFleet.NameOf(10_000_001);

    [Fact]
    public async Task Clock_get_returns_date_time()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();

        Guid id = system.Requests.Add(Meter, CosemOperation.Get, 8, "0-0:1.0.0.255", 2);
        RowState row = await system.Requests.WaitForFinalAsync(id, Wait);

        Assert.Equal(Status.Succeeded, row.Status);
        Assert.Null(row.ResultCode);
        Assert.Null(row.Error);
        var data = XElement.Parse(row.ResultXml!);
        Assert.Equal("OctetString", data.Name.LocalName);
        byte[] dateTime = Convert.FromHexString(data.Attribute("Value")!.Value);
        Assert.Equal(12, dateTime.Length);
        Assert.InRange((dateTime[0] << 8) | dateTime[1], DateTime.UtcNow.Year - 1, DateTime.UtcNow.Year + 1);
    }

    [Fact]
    public async Task Object_list_answered_in_blocks_returns_one_array()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();

        Guid id = system.Requests.Add(Meter, CosemOperation.Get, 15, "0-0:40.0.0.255", 2);
        RowState row = await system.Requests.WaitForFinalAsync(id, Wait);

        Assert.Equal(Status.Succeeded, row.Status);
        Assert.Null(row.Error);
        var data = XElement.Parse(row.ResultXml!);
        Assert.Equal("Array", data.Name.LocalName);
        Assert.True(Convert.ToInt32(data.Attribute("Qty")!.Value, 16) >= 11);
    }

    [Fact]
    public async Task Object_list_get_parses()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();

        Guid id = system.Requests.Add(Meter, CosemOperation.Get, 15, "0-0:40.0.0.255", 2);
        RowState row = await system.Requests.WaitForFinalAsync(id, Wait);

        Assert.Equal(Status.Succeeded, row.Status);
        IReadOnlyList<CosemDiscoveredObject> objects = CosemObjectListParser.Parse(row.ResultXml!).Value;
        Assert.Contains(objects, o => o.ClassId == 8 && o.Obis == "0-0:1.0.0.255");
        Assert.Contains(objects, o => o.ClassId == 15 && o.Obis == "0-0:40.0.0.255");
        Assert.All(objects, o => Assert.NotEmpty(o.Attributes));

        // The simulator's DLMS library counts the buffer's two selectors from 0; the COSEM page has to know such a list.
        CosemDiscoveredObject profile = Assert.Single(objects, o => o.Obis == "1-0:99.1.0.255");
        Assert.Equal([0, 1], Assert.Single(profile.Attributes, a => a.Index == 2).Selectors!);
    }

    [Fact]
    public async Task Free_form_get_serial_number()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();

        Guid id = system.Requests.Add(Meter, CosemOperation.Get, 1, "0-0:96.1.0.255", 2);
        RowState row = await system.Requests.WaitForFinalAsync(id, Wait);

        Assert.Equal(Status.Succeeded, row.Status);
        var data = XElement.Parse(row.ResultXml!);
        Assert.Equal("OctetString", data.Name.LocalName);
        Assert.Equal(Convert.ToHexString(Encoding.ASCII.GetBytes("10000001")), data.Attribute("Value")!.Value);
    }

    // A FID2 meter's request is encrypted and it takes long ones in blocks: the size it accepts is the library's to keep.
    [Fact]
    public async Task A_long_request_to_a_meter_is_not_measured()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();
        system.Profiles.SetMaxPduSize(Meter, 128);

        Guid id = system.Requests.Add(Meter, CosemOperation.Set, 1, "0-0:96.99.99.255", 2, $"<String Value=\"{new string('a', 300)}\" />");
        RowState row = await system.Requests.WaitForFinalAsync(id, Wait);

        Assert.Equal((Status.Failed, null), (row.Status, row.Error));
    }

    // Both are queued before the meter dials in, so both are claimed together and wait behind the first-contact read: each
    // runs in an association of its own, one after the other, and neither breaks the other's session.
    [Fact]
    public async Task Two_requests_to_one_meter_run_in_order_without_second_association()
    {
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        Guid first = system.Requests.Add(Meter, CosemOperation.Get, 8, "0-0:1.0.0.255", 2);
        Guid second = system.Requests.Add(Meter, CosemOperation.Get, 1, "0-0:96.1.0.255", 2);

        await system.AddFleetAsync(1);
        RowState one = await system.Requests.WaitForFinalAsync(first, Wait);
        RowState two = await system.Requests.WaitForFinalAsync(second, Wait);

        Assert.Equal(Status.Succeeded, one.Status);
        Assert.Equal(Status.Succeeded, two.Status);
        Assert.Equal([first, second], system.Requests.Completions);
        await system.WaitForAsync(online => online.LastReadings.Count == 1, Wait);
        Assert.Empty(system.OnlineDevices.Failures);
    }

    // Review Focus 1: the meter hangs up after its request is claimed and before it is sent. The row goes back to pending,
    // and is not claimed again while the meter is away.
    [Fact]
    public async Task Disconnected_meter_row_is_released()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();

        // Holding the meter's lock keeps the worker between its claim and its send.
        IAsyncDisposable session = await system.MeterSessions.EnterAsync(Meter, CancellationToken.None);
        Guid id = system.Requests.Add(Meter, CosemOperation.Get, 8, "0-0:1.0.0.255", 2);
        await system.Requests.WaitForAsync(id, s => s == Status.Claimed, Wait);

        await system.StopFleetsAsync();
        await system.WaitForAsync(online => online.OnlineCount == 0, Wait);
        await session.DisposeAsync();

        await WaitUntilAsync(() => system.Requests.Releases == 1, Wait);
        await Task.Delay(TimeSpan.FromSeconds(1));
        RowState row = system.Requests.Get(id);
        Assert.Equal(Status.Pending, row.Status);
        Assert.Equal(1, row.Claims);
        Assert.Null(row.Error);
    }

    // A request claimed but not yet sent when the Connector stops goes back to pending, and the next Connector sends it.
    [Fact]
    public async Task Shutdown_hands_back_an_unsent_request()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();
        IAsyncDisposable session = await system.MeterSessions.EnterAsync(Meter, CancellationToken.None);
        Guid id = system.Requests.Add(Meter, CosemOperation.Get, 8, "0-0:1.0.0.255", 2);
        await system.Requests.WaitForAsync(id, s => s == Status.Claimed, Wait);

        await system.RestartConnectorAsync();
        await session.DisposeAsync();

        Assert.Equal(1, system.Requests.Releases);
        RowState row = await system.Requests.WaitForFinalAsync(id, Wait);
        Assert.Equal(Status.Succeeded, row.Status);
        Assert.Equal(2, row.Claims);
    }

    // Shutdown while the request waits for the meter's lock: nothing was sent, so it goes back to pending.
    [Fact]
    public async Task Shutdown_during_the_lock_wait_leaves_the_request_pending()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();
        IAsyncDisposable session = await system.MeterSessions.EnterAsync(Meter, CancellationToken.None);
        Guid id = system.Requests.Add(Meter, CosemOperation.Get, 8, "0-0:1.0.0.255", 2);
        await system.Requests.WaitForAsync(id, s => s == Status.Claimed, Wait);

        await system.StopConnectorAsync();
        await session.DisposeAsync();

        RowState row = system.Requests.Get(id);
        Assert.Equal(Status.Pending, row.Status);
        Assert.Equal(1, system.Requests.Releases);
    }

    // Shutdown while a Set is on its way to the meter: the meter may have carried it out, so it is failed, never handed
    // back to be sent again.
    [Fact]
    public async Task Shutdown_during_a_send_fails_the_request_and_never_releases_it()
    {
        var sender = new HangingSender();
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(
            configure: services => services.AddSingleton<ICosemRequestSender>(sender));
        await system.AddFleetAsync(1);
        await system.WaitForAsync(online => online.LastReadings.Count == 1, Wait);
        Guid id = system.Requests.Add(Meter, CosemOperation.Set, 8, "0-0:1.0.0.255", 2, CosemData.HesTimeNowMarker);
        await sender.Started.Task.WaitAsync(Wait);

        await system.StopConnectorAsync();

        RowState row = system.Requests.Get(id);
        Assert.Equal(Status.Failed, row.Status);
        Assert.Null(row.ResultCode);
        Assert.Equal(CosemRequestWorker.StoppedInFlight, row.Error);
        Assert.Equal(0, system.Requests.Releases);
    }

    // M-1: while the request waited for the meter's lock, the task side failed it as silent. Once the lock is taken the
    // worker finds the row no longer claimed and never sends it: the meter must not act on a request the operator sees failed.
    [Fact]
    public async Task Request_failed_by_the_task_side_while_waiting_for_the_lock_is_never_sent()
    {
        var sender = new CountingSender();
        await using ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync(
            configure: services => services.AddSingleton<ICosemRequestSender>(sender));
        await system.AddFleetAsync(1);
        await system.WaitForAsync(online => online.LastReadings.Count == 1, Wait);
        IAsyncDisposable session = await system.MeterSessions.EnterAsync(Meter, CancellationToken.None);
        Guid id = system.Requests.Add(Meter, CosemOperation.Action, 70, "0-0:96.3.10.255", 1, "<Int8 Value=\"00\" />");
        await system.Requests.WaitForAsync(id, s => s == Status.Claimed, Wait);

        system.Requests.FailAsSilent(id, "silent");
        await session.DisposeAsync();
        await Task.Delay(TimeSpan.FromSeconds(1));

        Assert.Equal(0, sender.Sent);
        RowState row = system.Requests.Get(id);
        Assert.Equal(Status.Failed, row.Status);
        Assert.Equal("silent", row.Error);
        Assert.Empty(system.Requests.Completions);
    }

    // Review Focus 4: the meter refuses the object. That is the meter's answer (a result code), not a failure to send.
    [Fact]
    public async Task Unknown_object_returns_result_code_not_exception()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();

        Guid id = system.Requests.Add(Meter, CosemOperation.Get, 1, "0-0:99.99.99.255", 2);
        RowState row = await system.Requests.WaitForFinalAsync(id, Wait);

        Assert.Equal(Status.Failed, row.Status);
        Assert.Equal("UndefinedObject", row.ResultCode);
        Assert.Null(row.Error);
    }

    [Fact]
    public async Task Set_clock_now_then_get_reads_the_hes_time()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();

        Guid set = system.Requests.Add(Meter, CosemOperation.Set, 8, "0-0:1.0.0.255", 2, CosemData.HesTimeNowMarker);
        RowState setRow = await system.Requests.WaitForFinalAsync(set, Wait);
        Guid get = system.Requests.Add(Meter, CosemOperation.Get, 8, "0-0:1.0.0.255", 2);
        RowState getRow = await system.Requests.WaitForFinalAsync(get, Wait);

        Assert.Equal(Status.Succeeded, setRow.Status);
        Assert.Null(setRow.ResultCode);
        Assert.Null(setRow.Error);
        byte[] bytes = Convert.FromHexString(XElement.Parse(getRow.ResultXml!).Attribute("Value")!.Value);
        CosemDateTime read = CosemDateTime.FromBytes(bytes).Value;
        Assert.Equal((short)0, read.DeviationMinutes);
        Assert.InRange(read.ToUtc()!.Value, DateTime.UtcNow.AddSeconds(-5), DateTime.UtcNow.AddSeconds(5));
    }

    [Fact]
    public async Task Disconnect_then_reconnect_changes_the_output_state()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();

        Guid disconnect = system.Requests.Add(Meter, CosemOperation.Action, 70, "0-0:96.3.10.255", 1, CosemData.Integer(0));
        RowState disconnected = await system.Requests.WaitForFinalAsync(disconnect, Wait);
        Guid off = system.Requests.Add(Meter, CosemOperation.Get, 70, "0-0:96.3.10.255", 2);
        RowState outputOff = await system.Requests.WaitForFinalAsync(off, Wait);
        Guid reconnect = system.Requests.Add(Meter, CosemOperation.Action, 70, "0-0:96.3.10.255", 2, CosemData.Integer(0));
        RowState reconnected = await system.Requests.WaitForFinalAsync(reconnect, Wait);
        Guid on = system.Requests.Add(Meter, CosemOperation.Get, 70, "0-0:96.3.10.255", 2);
        RowState outputOn = await system.Requests.WaitForFinalAsync(on, Wait);

        Assert.All([disconnected, reconnected], row => Assert.Equal(Status.Succeeded, row.Status));
        Assert.All([disconnected, reconnected], row => Assert.Null(row.ResultCode));
        Assert.Equal("false", XElement.Parse(outputOff.ResultXml!).Attribute("Value")!.Value);
        Assert.Equal("true", XElement.Parse(outputOn.ResultXml!).Attribute("Value")!.Value);
    }

    // The curated clock.time-zone.set: attribute 3 of the clock takes minutes as an Int16 and gives them back.
    [Fact]
    public async Task Set_time_zone_then_get_returns_the_minutes()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();

        Guid set = system.Requests.Add(Meter, CosemOperation.Set, 8, "0-0:1.0.0.255", 3, """<Int16 Value="FF2E" />""");
        RowState setRow = await system.Requests.WaitForFinalAsync(set, Wait);
        Guid get = system.Requests.Add(Meter, CosemOperation.Get, 8, "0-0:1.0.0.255", 3);
        RowState getRow = await system.Requests.WaitForFinalAsync(get, Wait);

        Assert.Equal(Status.Succeeded, setRow.Status);
        Assert.Null(setRow.ResultCode);
        Assert.Null(setRow.Error);
        Assert.Equal(Status.Succeeded, getRow.Status);
        var data = XElement.Parse(getRow.ResultXml!);
        Assert.Equal("Int16", data.Name.LocalName);
        Assert.Equal("FF2E", data.Attribute("Value")!.Value);
    }

    // The curated profile.load-profile-1.capture: method 2 of the load profile appends one row now.
    [Fact]
    public async Task Capture_adds_one_entry_to_the_load_profile()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();

        int before = await EntriesInUseAsync(system);
        Guid capture = system.Requests.Add(Meter, CosemOperation.Action, 7, "1-0:99.1.0.255", 2, CosemData.Integer(0));
        RowState captured = await system.Requests.WaitForFinalAsync(capture, Wait);
        int after = await EntriesInUseAsync(system);

        Assert.Equal(Status.Succeeded, captured.Status);
        Assert.Null(captured.ResultCode);
        Assert.Null(captured.Error);
        Assert.Equal(before + 1, after);
    }

    private const string LoadProfile = "1-0:99.1.0.255";

    // The buffer holds yesterday by the meter's clock, at 15-minute steps: 06:00 to 08:00, ends included, is 9 rows.
    [Fact]
    public async Task Buffer_by_range_returns_rows_in_range()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();
        DateTime yesterday = (await MeterUtcAsync(system)).Date.AddDays(-1);
        DateTime from = yesterday.AddHours(6);
        DateTime to = yesterday.AddHours(8);

        RowState row = await ReadBufferAsync(system, CosemSelection.ByRange(from, to));

        Assert.Equal(Status.Succeeded, row.Status);
        Assert.Null(row.Error);
        XElement[] rows = Rows(row.ResultXml!);
        Assert.Equal(9, rows.Length);
        Assert.All(rows, r => Assert.InRange(CaptureTime(r), from, to));
    }

    [Fact]
    public async Task Buffer_by_entry_returns_newest_rows()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();

        RowState newest = await ReadBufferAsync(system, CosemSelection.ByEntry(95, 96));
        RowState all = await ReadBufferAsync(system, CosemSelection.ByEntry(1, 96));

        Assert.Equal(Status.Succeeded, newest.Status);
        Assert.Null(newest.Error);
        XElement[] rows = Rows(newest.ResultXml!);
        Assert.Equal(2, rows.Length);
        Assert.Equal(Rows(all.ResultXml!).Max(CaptureTime), CaptureTime(rows[1]));
    }

    [Fact]
    public async Task Buffer_by_entry_past_end_is_clamped_or_refused_without_exception()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();

        RowState row = await ReadBufferAsync(system, CosemSelection.ByEntry(200, 210));

        Assert.Null(row.Error);
        if (row.Status == Status.Succeeded)
        {
            Assert.Empty(Rows(row.ResultXml!));
        }
        else
        {
            Assert.Equal(Status.Failed, row.Status);
            Assert.NotNull(row.ResultCode);
        }
    }

    private static async Task<RowState> ReadBufferAsync(ConnectorAndFleet system, CosemSelection selection)
    {
        (byte selector, string parameters) = CosemAccessSelection.Build(selection);
        Guid id = system.Requests.Add(Meter, CosemOperation.Get, 7, LoadProfile, 2, accessSelector: selector, accessXml: parameters);
        return await system.Requests.WaitForFinalAsync(id, Wait);
    }

    private static async Task<DateTime> MeterUtcAsync(ConnectorAndFleet system)
    {
        Guid id = system.Requests.Add(Meter, CosemOperation.Get, 8, "0-0:1.0.0.255", 2);
        RowState row = await system.Requests.WaitForFinalAsync(id, Wait);
        Assert.Equal(Status.Succeeded, row.Status);
        return CosemDateTime.FromBytes(Convert.FromHexString(XElement.Parse(row.ResultXml!).Attribute("Value")!.Value)).Value.ToUtc()!.Value;
    }

    private static XElement[] Rows(string resultXml)
    {
        var data = XElement.Parse(resultXml);
        Assert.Equal("Array", data.Name.LocalName);
        XElement[] rows = [.. data.Elements()];
        Assert.All(rows, r => Assert.Equal("Structure", r.Name.LocalName));
        return rows;
    }

    private static DateTime CaptureTime(XElement row)
    {
        string hex = row.Elements().First().Attribute("Value")!.Value;
        return CosemDateTime.FromBytes(Convert.FromHexString(hex)).Value.ToUtc()!.Value;
    }

    private static async Task<int> EntriesInUseAsync(ConnectorAndFleet system)
    {
        Guid id = system.Requests.Add(Meter, CosemOperation.Get, 7, "1-0:99.1.0.255", 7);
        RowState row = await system.Requests.WaitForFinalAsync(id, Wait);
        Assert.Equal(Status.Succeeded, row.Status);

        return Convert.ToInt32(XElement.Parse(row.ResultXml!).Attribute("Value")!.Value, 16);
    }

    // A write the meter refuses parses to the meter's own error code.
    [Fact]
    public async Task Write_to_a_read_only_attribute_returns_the_meters_result_code()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();

        Guid id = system.Requests.Add(Meter, CosemOperation.Set, 1, "0-0:96.1.0.255", 2, CosemData.OctetString([1, 2]));
        RowState row = await system.Requests.WaitForFinalAsync(id, Wait);

        Assert.Equal(Status.Failed, row.Status);
        Assert.Equal("ReadWriteDenied", row.ResultCode);
        Assert.Null(row.Error);
    }

    // Attributes a plain Get does not serve here: selective access is needed, or the meter keeps the value back.
    private static readonly HashSet<string> NotPlainReadable = ["secret", "user_list", "current_user"];

    [Fact]
    public async Task Every_fid2_object_answers_get_of_each_readable_attribute()
    {
        await using ConnectorAndFleet system = await StartWithOneMeterAsync();
        var queued = new List<(string Obis, byte Index, Guid Id)>();
        foreach (CosemObjectDefinition item in Fid2CosemObjects.Instance.Objects)
        {
            CosemInterfaceClass cosemClass = CosemInterfaceClasses.Find(item.ClassId)!;
            foreach (CosemAttributeDefinition attribute in cosemClass.Attributes)
            {
                if (attribute.NeedsSelectiveAccess || NotPlainReadable.Contains(attribute.Name))
                {
                    continue;
                }

                queued.Add((item.Obis, attribute.Index, system.Requests.Add(Meter, CosemOperation.Get, item.ClassId, item.Obis, attribute.Index)));
            }
        }

        var failures = new List<string>();
        foreach ((string obis, byte index, Guid id) in queued)
        {
            RowState row = await system.Requests.WaitForFinalAsync(id, Wait);
            if (row.Status != Status.Succeeded || row.ResultXml is null)
            {
                failures.Add($"{obis}/{index}: {row.ResultCode ?? row.Error ?? "no result"}");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static async Task<ConnectorAndFleet> StartWithOneMeterAsync()
    {
        ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddFleetAsync(1);
        await system.WaitForAsync(online => online.LastReadings.Count == 1, Wait);
        return system;
    }

    /// <summary>A sender whose request never comes back: it waits until the Connector stops.</summary>
    private sealed class HangingSender : ICosemRequestSender
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<CosemSendResult> SendAsync(DeviceConnection connection, CosemWork work, DeviceEndpoint? behindGateway, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new CosemSendResult(true, null, null, null);
        }
    }

    /// <summary>A sender that only counts what it was asked to send.</summary>
    private sealed class CountingSender : ICosemRequestSender
    {
        private int sent;

        public int Sent => Volatile.Read(ref sent);

        public Task<CosemSendResult> SendAsync(DeviceConnection connection, CosemWork work, DeviceEndpoint? behindGateway, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref sent);
            return Task.FromResult(new CosemSendResult(true, null, null, null));
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        DateTimeOffset deadline = DateTimeOffset.UtcNow + timeout;
        while (!condition())
        {
            if (DateTimeOffset.UtcNow > deadline)
            {
                Assert.Fail($"Condition not met within {timeout}.");
            }

            await Task.Delay(50);
        }
    }
}
