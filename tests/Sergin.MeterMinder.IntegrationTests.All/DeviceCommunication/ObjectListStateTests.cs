using System.Data.Common;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetByDevice;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The object list state in SQL, on the device profile list, its count and the by-device detail: the same cases as the rule in
/// C# (<see cref="ObjectListCases"/>), what never counts as a difference, and the two list filters. Every test works on a model
/// of its own; the firmware copies, lists and read records are written straight to <c>dc</c>.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class ObjectListStateTests(SerginWebApiFactory<Program> factory)
{
    private readonly DeviceProfileCommandTests commands = new(factory);

    [Theory]
    [MemberData(nameof(ObjectListCases.All), MemberType = typeof(ObjectListCases))]
    public async Task Sql_state_matches_the_case(string name, CosemObjectRow[]? firmware, CosemObjectRow[]? device, ObjectListState expected)
    {
        Fleet fleet = await FleetAsync(1);
        await ExpectAsync(fleet.Devices[0], await FirmwareAsync(fleet, firmware));
        await DiscoverAsync(fleet.Devices[0], device);

        await AssertStateAsync(fleet.Devices[0], expected, name);
    }

    [Fact]
    public async Task Access_modes_alone_never_differ()
    {
        Fleet fleet = await FleetAsync(1);
        await ExpectAsync(fleet.Devices[0], await FirmwareAsync(fleet, [ObjectListCases.Clock]));
        await DiscoverAsync(fleet.Devices[0], [ObjectListCases.Clock], attributes: """[{"index":2,"mode":0}]""");

        await AssertStateAsync(fleet.Devices[0], ObjectListState.Matches);
    }

    [Fact]
    public async Task No_expected_firmware_is_NoFirmwareList()
    {
        Fleet fleet = await FleetAsync(1);
        await FirmwareAsync(fleet, [ObjectListCases.Clock]);
        await DiscoverAsync(fleet.Devices[0], [ObjectListCases.Energy]);

        await AssertStateAsync(fleet.Devices[0], ObjectListState.NoFirmwareList);
    }

    [Fact]
    public async Task Removed_firmware_copy_is_NoFirmwareList()
    {
        Fleet fleet = await FleetAsync(1);
        Guid firmware = await FirmwareAsync(fleet, [ObjectListCases.Clock]);
        await ExpectAsync(fleet.Devices[0], firmware);
        await DiscoverAsync(fleet.Devices[0], [ObjectListCases.Energy]);
        await AssertStateAsync(fleet.Devices[0], ObjectListState.Differs);

        await ExecuteAsync("UPDATE dc.firmware_version SET removed_at_utc = now() WHERE firmware_version_id = @firmware;", new { firmware });

        await AssertStateAsync(fleet.Devices[0], ObjectListState.NoFirmwareList);
    }

    [Fact]
    public async Task Differs_filter_returns_only_differs()
    {
        Fleet fleet = await FleetAsync(4);
        Guid firmware = await FirmwareAsync(fleet, [ObjectListCases.Clock]);
        (Device noList, Device notDiscovered, Device matches, Device differs) = (fleet.Devices[0], fleet.Devices[1], fleet.Devices[2], fleet.Devices[3]);
        await DiscoverAsync(noList, [ObjectListCases.Clock]);
        await ExpectAsync(notDiscovered, firmware);
        await ExpectAsync(matches, firmware);
        await DiscoverAsync(matches, [ObjectListCases.Clock]);
        await ExpectAsync(differs, firmware);
        await DiscoverAsync(differs, [ObjectListCases.Energy]);
        await AssertStateAsync(noList, ObjectListState.NoFirmwareList);
        await AssertStateAsync(notDiscovered, ObjectListState.NotDiscovered);
        await AssertStateAsync(matches, ObjectListState.Matches);

        ListQueryResponse<GetDeviceProfileListItem> all = await ListAsync(fleet.ModelName);
        ListQueryResponse<GetDeviceProfileListItem> found = await ListAsync(fleet.ModelName, DeviceProfileListFields.ObjectListDiffers, "true");

        Assert.Equal(4, all.Total);
        Assert.Equal(1, found.Total);
        GetDeviceProfileListItem item = Assert.Single(found.Data);
        Assert.Equal(differs.Text, item.DeviceIdText);
        Assert.Equal(ObjectListState.Differs, item.ObjectListState);
    }

    /// <summary>
    /// The second page at three rows a page, with and without the filter: its rows, their order, their states and the total. The model sort
    /// ties on every row, so the profile's id alone orders it.
    /// </summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData(null, true)]
    [InlineData(DeviceProfileListFields.DeviceIdText, false)]
    [InlineData(DeviceProfileListFields.DeviceIdText, true)]
    [InlineData(DeviceProfileListFields.ModelName, false)]
    [InlineData(DeviceProfileListFields.ModelName, true)]
    public async Task Later_page_keeps_rows_order_states_and_total(string? sortedBy, bool differsOnly)
    {
        const int pageSize = 3;
        ObjectListState[] states =
        [
            ObjectListState.Differs, ObjectListState.Matches, ObjectListState.Differs, ObjectListState.NotDiscovered,
            ObjectListState.Differs, ObjectListState.NoFirmwareList, ObjectListState.Differs, ObjectListState.Differs,
        ];
        Fleet fleet = await FleetAsync(states.Length);
        Guid firmware = await FirmwareAsync(fleet, [ObjectListCases.Clock]);

        foreach ((Device device, ObjectListState state) in fleet.Devices.Zip(states))
        {
            if (state != ObjectListState.NoFirmwareList)
            {
                await ExpectAsync(device, firmware);
            }

            if (state != ObjectListState.NotDiscovered)
            {
                await DiscoverAsync(device, [state == ObjectListState.Differs ? ObjectListCases.Energy : ObjectListCases.Clock]);
            }
        }

        IEnumerable<(Device Device, ObjectListState State)> matching =
            fleet.Devices.Zip(states).Where(row => !differsOnly || row.Second == ObjectListState.Differs);
        IEnumerable<(Device Device, ObjectListState State)> ordered = sortedBy == DeviceProfileListFields.DeviceIdText
            ? matching.OrderByDescending(row => row.Device.Text, StringComparer.Ordinal)
            : matching.OrderBy(row => row.Device.Profile.ToString(), StringComparer.Ordinal);

        ListQueryResponse<GetDeviceProfileListItem> page = await ListAsync(
            fleet.ModelName,
            differsOnly ? DeviceProfileListFields.ObjectListDiffers : null,
            "true",
            Paggination.Create(pageSize, 2),
            sortedBy is null ? null : Sorting.Create($$"""[{"id":"{{sortedBy}}","desc":true}]"""));

        Assert.Equal(matching.Count(), page.Total);
        Assert.Equal(
            ordered.Skip(pageSize).Take(pageSize).Select(row => (row.Device.Profile, row.Device.Text, row.State)),
            page.Data.Select(item => (item.Id, item.DeviceIdText, item.ObjectListState)));
    }

    [Fact]
    public async Task Firmware_filter_returns_devices_expecting_it()
    {
        Fleet fleet = await FleetAsync(4);
        Guid firmware = await FirmwareAsync(fleet, rows: null);
        await ExpectAsync(fleet.Devices[0], firmware);
        await ExpectAsync(fleet.Devices[1], firmware);
        await ExpectAsync(fleet.Devices[2], await FirmwareAsync(fleet, rows: null));

        ListQueryResponse<GetDeviceProfileListItem> found =
            await ListAsync(term: null, DeviceProfileListFields.ExpectedFirmwareId, firmware.ToString());

        Assert.Equal(2, found.Total);
        Assert.Equal(
            new[] { fleet.Devices[0].Text, fleet.Devices[1].Text }.Order(StringComparer.Ordinal),
            found.Data.Select(item => item.DeviceIdText).Order(StringComparer.Ordinal));
    }

    // The list item and the by-device detail: one state.
    private async Task AssertStateAsync(Device device, ObjectListState expected, string? because = null)
    {
        GetDeviceProfileListItem listed = Assert.Single((await ListAsync(device.Text)).Data);

        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<DeviceProfileQueryResponse> detail = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendAsync(new GetDeviceProfileByDeviceIdQueryCommand(device.Id));
        Assert.False(detail.IsError, detail.IsError ? detail.FirstError.Description : string.Empty);

        Assert.True(expected == listed.ObjectListState, $"List, {because}: expected {expected}, got {listed.ObjectListState}.");
        Assert.True(expected == detail.Value.ObjectListState, $"Detail, {because}: expected {expected}, got {detail.Value.ObjectListState}.");
    }

    private async Task<ListQueryResponse<GetDeviceProfileListItem>> ListAsync(
        string? term, string? field = null, string? value = null, Paggination? page = null, Sorting? sorting = null)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<ListQueryResponse<GetDeviceProfileListItem>> listed = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendAsync(
            new GetDeviceProfileListQueryCommand(
                page ?? Paggination.Create(50, 1),
                term is null ? null : new Term(term),
                field is null ? null : Filtering.Create($$"""[{"id":"{{field}}","value":"{{value}}","mode":"equals"}]"""),
                sorting));
        Assert.False(listed.IsError, listed.IsError ? listed.FirstError.Description : string.Empty);

        return listed.Value;
    }

    // ---- setup --------------------------------------------------------------------------------------------------------------

    private sealed record Device(Guid Id, Guid Profile, string Text);

    private sealed record Fleet(Guid Model, string ModelName, IReadOnlyList<Device> Devices);

    /// <summary>A model of its own and <paramref name="count"/> DeviceManagement devices on it, each with its profile open.</summary>
    private async Task<Fleet> FleetAsync(int count)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (_, _, Guid model, string modelName) = await DeviceProfileCommandTests.CreateNamedModelAsync(dispatcher);
        List<Device> devices = [];

        for (int i = 0; i < count; i++)
        {
            string text = $"device-{Guid.CreateVersion7()}";
            Guid device = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, text);
            devices.Add(new Device(device, (await commands.WaitForLiveProfileAsync(device)).Id.Value, text));
        }

        return new Fleet(model, modelName, devices);
    }

    /// <summary>A live firmware copy of the fleet's model, with an object list unless <paramref name="rows"/> is null.</summary>
    private async Task<Guid> FirmwareAsync(Fleet fleet, CosemObjectRow[]? rows)
    {
        var firmware = Guid.CreateVersion7();
        await ExecuteAsync(
            """
            INSERT INTO dc.firmware_version (firmware_version_id, device_model_id, version, source_occurred_at_utc)
            VALUES (@firmware, @model, '1.0.0', now());
            """,
            new { firmware, model = fleet.Model });

        if (rows is null)
        {
            return firmware;
        }

        await ExecuteAsync(
            """
            INSERT INTO dc.firmware_object_list (firmware_version_id, source, created_at_utc, created_by, row_version)
            VALUES (@firmware, 'Manual', now(), gen_random_uuid(), gen_random_uuid());
            """,
            new { firmware });

        foreach (CosemObjectRow row in rows)
        {
            await ExecuteAsync(
                """
                INSERT INTO dc.firmware_cosem_object (firmware_version_id, class_id, obis, version, created_at_utc, created_by)
                VALUES (@firmware, @classId, @obis, @version, now(), gen_random_uuid());
                """,
                new { firmware, classId = (int)row.ClassId, obis = row.Obis, version = (short)row.Version });
        }

        return firmware;
    }

    private Task ExpectAsync(Device device, Guid firmware) => ExecuteAsync(
        "UPDATE dc.device_profile SET expected_firmware_id = @firmware WHERE id = @profile;", new { firmware, profile = device.Profile });

    /// <summary>What a successful object list read leaves: the rows and the read record; nothing when <paramref name="rows"/> is null.</summary>
    private async Task DiscoverAsync(Device device, CosemObjectRow[]? rows, string attributes = "[]")
    {
        if (rows is null)
        {
            return;
        }

        await ExecuteAsync(
            "INSERT INTO dc.device_object_list_read (device_profile_id, read_at_utc, object_count) VALUES (@profile, now(), @count);",
            new { profile = device.Profile, count = rows.Length });

        foreach (CosemObjectRow row in rows)
        {
            await ExecuteAsync(
                """
                INSERT INTO dc.cosem_object (device_profile_id, class_id, version, obis, attribute_access, method_access, read_at_utc)
                VALUES (@profile, @classId, @version, @obis, @attributes::jsonb, '[]'::jsonb, now());
                """,
                new { profile = device.Profile, classId = (int)row.ClassId, version = (short)row.Version, obis = row.Obis, attributes });
        }
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await Dapper.SqlMapper.ExecuteAsync(connection, sql, parameters);
    }
}
