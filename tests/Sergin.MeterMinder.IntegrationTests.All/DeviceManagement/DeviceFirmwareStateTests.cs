using System.Data.Common;
using Dapper;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.SetExpectedFirmware;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Add;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Remove;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Update;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.MeterMinder.IntegrationTests.All.Lists;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceManagement;

/// <summary>
/// A device's firmware state is decided in SQL, never stored: NotReported, NoVersionsDefined, Matches, Unknown, Differs,
/// NotExpected, in that order. The detail, the list and the mismatch filter (Differs or Unknown, in the current scope) share
/// one expression, so editing a version, removing it or setting the expected one needs no recompute.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceFirmwareStateTests(SerginWebApiFactory<Program> factory)
{
    private static readonly DateTime readAt = new(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task State_is_each_of_six()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await ModelAsync(dispatcher, marker);
        (_, DeviceModelInternalId bare) = await ModelAsync(dispatcher, marker);
        Guid expected = await AddFirmwareAsync(dispatcher, manufacturer, model, "1.0");
        await AddFirmwareAsync(dispatcher, manufacturer, model, "2.0");

        Guid notReported = await DeviceAsync(dispatcher, marker, model);
        Guid noVersions = await DeviceAsync(dispatcher, marker, bare);
        Guid matches = await DeviceAsync(dispatcher, marker, model);
        Guid unknown = await DeviceAsync(dispatcher, marker, model);
        Guid differs = await DeviceAsync(dispatcher, marker, model);
        Guid notExpected = await DeviceAsync(dispatcher, marker, model);

        await ReportAsync(noVersions, "9.9");
        await ReportAsync(matches, "1.0");
        await ReportAsync(unknown, "7.7");
        await ReportAsync(differs, "2.0");
        await ReportAsync(notExpected, "2.0");
        foreach (Guid device in new[] { matches, unknown, differs })
        {
            await ExpectAsync(dispatcher, device, expected);
        }

        IReadOnlyDictionary<Guid, GetDeviceListItem> list = await ListAsync(dispatcher, marker);

        Assert.Equal(FirmwareState.NotReported, list[notReported].FirmwareState);
        Assert.Equal(FirmwareState.NoVersionsDefined, list[noVersions].FirmwareState);
        Assert.Equal(FirmwareState.Matches, list[matches].FirmwareState);
        Assert.Equal(FirmwareState.Unknown, list[unknown].FirmwareState);
        Assert.Equal(FirmwareState.Differs, list[differs].FirmwareState);
        Assert.Equal(FirmwareState.NotExpected, list[notExpected].FirmwareState);
        Assert.Equal("7.7", list[unknown].ReportedFirmware);
        Assert.Null(list[notReported].ReportedFirmware);
    }

    [Fact]
    public async Task State_of_a_reported_text_the_connector_would_have_trimmed_is_compared_as_stored()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await ModelAsync(dispatcher, marker);
        Guid expected = await AddFirmwareAsync(dispatcher, manufacturer, model, "  1.0.0  ");
        Guid device = await DeviceAsync(dispatcher, marker, model);
        await ExpectAsync(dispatcher, device, expected);

        // The Connector stores the text with spaces and trailing NULs removed; the version is trimmed on save.
        await ReportAsync(device, "1.0.0");

        Assert.Equal(FirmwareState.Matches, (await GetAsync(dispatcher, device)).FirmwareState);
    }

    [Fact]
    public async Task No_versions_defined_is_not_a_mismatch()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        (_, DeviceModelInternalId model) = await ModelAsync(dispatcher, marker);
        Guid device = await DeviceAsync(dispatcher, marker, model);
        await ReportAsync(device, "anything");

        Assert.Equal(FirmwareState.NoVersionsDefined, (await GetAsync(dispatcher, device)).FirmwareState);
        Assert.Empty((await ListAsync(dispatcher, marker, mismatchOnly: true)).Keys);
    }

    [Fact]
    public async Task Mismatch_filter_returns_differs_and_unknown_in_current_scope_only()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await ModelAsync(dispatcher, marker);
        Guid one = await AddFirmwareAsync(dispatcher, manufacturer, model, "1.0");
        await AddFirmwareAsync(dispatcher, manufacturer, model, "2.0");

        Guid matches = await DeviceAsync(dispatcher, marker, model);
        Guid differs = await DeviceAsync(dispatcher, marker, model);
        Guid unknown = await DeviceAsync(dispatcher, marker, model);
        Guid notExpected = await DeviceAsync(dispatcher, marker, model);
        Guid outside = await DeviceAsync(dispatcher, marker, model);
        await ReportAsync(matches, "1.0");
        await ReportAsync(differs, "2.0");
        await ReportAsync(unknown, "3.0");
        await ReportAsync(notExpected, "2.0");
        await ReportAsync(outside, "3.0");
        foreach (Guid device in new[] { matches, differs })
        {
            await ExpectAsync(dispatcher, device, one);
        }

        await MoveOutOfReachAsync(outside);

        ListQueryResponse<GetDeviceListItem> filtered = await ListPageAsync(dispatcher, marker, mismatchOnly: true);

        Assert.Equal([differs, unknown], filtered.Data.Select(item => item.Id).Order());
        Assert.Equal(2, filtered.Total);
    }

    [Fact]
    public async Task Editing_version_text_changes_state_without_recompute()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await ModelAsync(dispatcher, marker);
        Guid version = await AddFirmwareAsync(dispatcher, manufacturer, model, "1.0");
        Guid device = await DeviceAsync(dispatcher, marker, model);
        await ExpectAsync(dispatcher, device, version);
        await ReportAsync(device, "1.0");
        Assert.Equal(FirmwareState.Matches, (await GetAsync(dispatcher, device)).FirmwareState);

        ErrorOr<UpdateFirmwareVersionCommandResponse> renamed = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new UpdateFirmwareVersionCommand(manufacturer, model, new FirmwareVersionId(version), new FirmwareVersionText("1.1"), null, null));
        Assert.False(renamed.IsError, renamed.IsError ? renamed.FirstError.Description : string.Empty);

        // The expected version now reads 1.1 and the meter still says 1.0: no other version exists, so the text is unknown.
        Assert.Equal(FirmwareState.Unknown, (await GetAsync(dispatcher, device)).FirmwareState);

        await ReportAsync(device, "1.1", readAt.AddMinutes(1));
        Assert.Equal(FirmwareState.Matches, (await GetAsync(dispatcher, device)).FirmwareState);
    }

    [Fact]
    public async Task Readded_version_matches_again()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await ModelAsync(dispatcher, marker);
        await AddFirmwareAsync(dispatcher, manufacturer, model, "keep");
        Guid version = await AddFirmwareAsync(dispatcher, manufacturer, model, "3.0");
        Guid device = await DeviceAsync(dispatcher, marker, model);
        await ReportAsync(device, "3.0");
        Assert.Equal(FirmwareState.NotExpected, (await GetAsync(dispatcher, device)).FirmwareState);

        ErrorOr<RemoveFirmwareVersionCommandResponse> removed = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new RemoveFirmwareVersionCommand(manufacturer, model, new FirmwareVersionId(version)));
        Assert.False(removed.IsError, removed.IsError ? removed.FirstError.Description : string.Empty);
        Assert.Equal(FirmwareState.Unknown, (await GetAsync(dispatcher, device)).FirmwareState);

        await AddFirmwareAsync(dispatcher, manufacturer, model, "3.0");

        Assert.Equal(FirmwareState.NotExpected, (await GetAsync(dispatcher, device)).FirmwareState);
    }

    [Fact]
    public async Task Detail_shows_reported_firmware_and_state()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await ModelAsync(dispatcher, marker);
        Guid version = await AddFirmwareAsync(dispatcher, manufacturer, model, "1.0");
        await AddFirmwareAsync(dispatcher, manufacturer, model, "2.0");
        Guid device = await DeviceAsync(dispatcher, marker, model);
        await ExpectAsync(dispatcher, device, version);

        DeviceQueryResponse before = await GetAsync(dispatcher, device);
        Assert.Equal(FirmwareState.NotReported, before.FirmwareState);
        Assert.Null(before.ReportedFirmware);
        Assert.Null(before.ReportedFirmwareAtUtc);

        await ReportAsync(device, "2.0");

        DeviceQueryResponse detail = await GetAsync(dispatcher, device);
        Assert.Equal("2.0", detail.ReportedFirmware);
        Assert.Equal(readAt, detail.ReportedFirmwareAtUtc);
        Assert.Equal(FirmwareState.Differs, detail.FirmwareState);
        Assert.Equal("1.0", detail.ExpectedFirmwareVersion);
    }

    private async Task ReportAsync(Guid device, string firmware, DateTime? at = null)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await connection.ExecuteAsync(
            """
            INSERT INTO dm.device_firmware_report (device_id, firmware, read_at_utc, source_occurred_at_utc)
            VALUES (@device, @firmware, @at, @at)
            ON CONFLICT (device_id) DO UPDATE SET firmware = EXCLUDED.firmware, read_at_utc = EXCLUDED.read_at_utc,
                source_occurred_at_utc = EXCLUDED.source_occurred_at_utc
            """,
            new { device, firmware, at = at ?? readAt });
    }

    private async Task MoveOutOfReachAsync(Guid device)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await connection.ExecuteAsync(
            "UPDATE dm.device SET scope_id = @scope, scope_path = 'other_root'::ltree WHERE id = @device",
            new { scope = Guid.CreateVersion7(), device });
    }

    private static async Task<(ManufacturerId Manufacturer, DeviceModelInternalId Model)> ModelAsync(ISerginDispatcher dispatcher, string marker)
    {
        ManufacturerId manufacturer = await CatalogSeed.ManufacturerAsync(dispatcher, $"maker-{CatalogSeed.Marker()}-{marker}");
        DeviceModelInternalId model = await CatalogSeed.ModelAsync(dispatcher, manufacturer, $"model-{CatalogSeed.Marker()}");

        return (manufacturer, model);
    }

    private static Task<Guid> DeviceAsync(ISerginDispatcher dispatcher, string marker, DeviceModelInternalId model) =>
        CatalogSeed.DeviceAsync(dispatcher, $"{marker}-{CatalogSeed.Marker()}", model);

    private static async Task<Guid> AddFirmwareAsync(
        ISerginDispatcher dispatcher, ManufacturerId manufacturer, DeviceModelInternalId model, string version)
    {
        ErrorOr<AddFirmwareVersionCommandResponse> added = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new AddFirmwareVersionCommand(manufacturer, model, new FirmwareVersionText(version), null, null));
        Assert.False(added.IsError, added.IsError ? added.FirstError.Description : string.Empty);

        return added.Value.Id;
    }

    private static async Task ExpectAsync(ISerginDispatcher dispatcher, Guid device, Guid firmware)
    {
        ErrorOr<SetDeviceExpectedFirmwareCommandResponse> set = await dispatcher.SendAtDeviceVersionAsync(
            device, new SetDeviceExpectedFirmwareCommand(new DeviceIntenralId(device), new FirmwareVersionId(firmware)));
        Assert.False(set.IsError, set.IsError ? set.FirstError.Description : string.Empty);
    }

    private static async Task<DeviceQueryResponse> GetAsync(ISerginDispatcher dispatcher, Guid device)
    {
        ErrorOr<DeviceQueryResponse> detail = await dispatcher.SendAsync(new GetDeviceByIdQueryCommand(new DeviceIntenralId(device)));
        Assert.False(detail.IsError, detail.IsError ? detail.FirstError.Description : string.Empty);

        return detail.Value;
    }

    private static async Task<IReadOnlyDictionary<Guid, GetDeviceListItem>> ListAsync(
        ISerginDispatcher dispatcher, string marker, bool mismatchOnly = false) =>
        (await ListPageAsync(dispatcher, marker, mismatchOnly)).Data.ToDictionary(item => item.Id);

    private static async Task<ListQueryResponse<GetDeviceListItem>> ListPageAsync(ISerginDispatcher dispatcher, string marker, bool mismatchOnly)
    {
        Filtering? filtering = mismatchOnly
            ? Filtering.Create($$"""[{"id":"{{DeviceListFields.FirmwareMismatch}}","value":"true","mode":"equals"}]""")
            : null;

        ErrorOr<ListQueryResponse<GetDeviceListItem>> result = await dispatcher.SendAsync(
            new GetDeviceListQueryCommand(Paggination.Create(100, 1), new Term(marker), filtering));
        Assert.False(result.IsError, result.IsError ? result.FirstError.Description : string.Empty);

        return result.Value;
    }
}
