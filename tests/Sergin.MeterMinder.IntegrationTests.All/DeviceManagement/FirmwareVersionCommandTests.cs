using System.Data.Common;
using System.Globalization;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Add;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Remove;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Update;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.DeviceManagement.Infrastructure.Data;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceManagement;

/// <summary>
/// A firmware version is an entity inside the Manufacturer aggregate, owned by a device model: it comes into being only
/// through Manufacturer.AddFirmware, which trims its text and refuses one the model already uses, and the partial unique
/// index on dm.firmware_version (device_model_id, version) is the guarantee. Dispatched through ISerginDispatcher, as a
/// Blazor page does.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class FirmwareVersionCommandTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task Add_trims_and_stores_version()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CreateModelAsync(dispatcher);

        await AddAsync(dispatcher, manufacturer, model, "  1.2.0 ", new DateOnly(2026, 3, 1), "  first  ");

        FirmwareVersionListItem item = Assert.Single(await ListAsync(dispatcher, manufacturer, model));
        Assert.Equal("1.2.0", item.Version);
        Assert.Equal(new DateOnly(2026, 3, 1), item.ReleaseDate);
        Assert.Equal("first", item.Note);
        Assert.Equal(0, item.DevicesExpecting);
    }

    [Fact]
    public async Task Add_duplicate_version_in_model_is_refused()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CreateModelAsync(dispatcher);
        await AddAsync(dispatcher, manufacturer, model, "1.0.0");

        // The same text once trimmed is still the same version.
        ErrorOr<AddFirmwareVersionCommandResponse> again = await TryAddAsync(dispatcher, manufacturer, model, " 1.0.0");

        Assert.True(again.IsError);
        Error error = Assert.Single(again.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(FirmwareVersion.Version), error.Code);
        Assert.Single(await ListAsync(dispatcher, manufacturer, model));
    }

    [Fact]
    public async Task Same_version_in_two_models_is_allowed()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (ManufacturerId manufacturer, DeviceModelInternalId first) = await CreateModelAsync(dispatcher);
        DeviceModelInternalId second = await AddModelAsync(dispatcher, manufacturer);

        await AddAsync(dispatcher, manufacturer, first, "2.0");
        await AddAsync(dispatcher, manufacturer, second, "2.0");

        Assert.Single(await ListAsync(dispatcher, manufacturer, first));
        Assert.Single(await ListAsync(dispatcher, manufacturer, second));
    }

    [Fact]
    public async Task Version_over_100_or_note_over_500_is_refused()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CreateModelAsync(dispatcher);

        ErrorOr<AddFirmwareVersionCommandResponse> longVersion =
            await TryAddAsync(dispatcher, manufacturer, model, new string('v', 101));
        ErrorOr<AddFirmwareVersionCommandResponse> longNote =
            await TryAddAsync(dispatcher, manufacturer, model, "1.0", note: new string('n', 501));
        ErrorOr<AddFirmwareVersionCommandResponse> blank = await TryAddAsync(dispatcher, manufacturer, model, "   ");
        ErrorOr<AddFirmwareVersionCommandResponse> edge =
            await TryAddAsync(dispatcher, manufacturer, model, new string('v', 100), note: new string('n', 500));

        Assert.Contains(longVersion.Errors, error => error.Code == nameof(AddFirmwareVersionCommand.Version));
        Assert.Contains(longNote.Errors, error => error.Code == nameof(AddFirmwareVersionCommand.Note));
        Assert.Contains(blank.Errors, error => error.Code == nameof(AddFirmwareVersionCommand.Version));
        Assert.False(edge.IsError, edge.IsError ? edge.FirstError.Description : string.Empty);
        Assert.Single(await ListAsync(dispatcher, manufacturer, model));
    }

    [Fact]
    public async Task Update_changes_text_date_and_note()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CreateModelAsync(dispatcher);
        Guid id = await AddAsync(dispatcher, manufacturer, model, "1.0.0");
        await AddAsync(dispatcher, manufacturer, model, "1.1.0");

        ErrorOr<UpdateFirmwareVersionCommandResponse> updated = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value,
            new UpdateFirmwareVersionCommand(
                manufacturer, model, new FirmwareVersionId(id), new FirmwareVersionText(" 1.0.1 "),
                new DateOnly(2026, 5, 6), new FirmwareVersionNote("fixed")));
        Assert.False(updated.IsError, updated.IsError ? updated.FirstError.Description : string.Empty);

        FirmwareVersionListItem item = Assert.Single(await ListAsync(dispatcher, manufacturer, model), row => row.Id == id);
        Assert.Equal("1.0.1", item.Version);
        Assert.Equal(new DateOnly(2026, 5, 6), item.ReleaseDate);
        Assert.Equal("fixed", item.Note);

        // Keeping its own text succeeds; taking a sibling's is refused.
        ErrorOr<UpdateFirmwareVersionCommandResponse> same = await UpdateTextAsync(dispatcher, manufacturer, model, id, "1.0.1");
        ErrorOr<UpdateFirmwareVersionCommandResponse> taken = await UpdateTextAsync(dispatcher, manufacturer, model, id, "1.1.0");

        Assert.False(same.IsError);
        Assert.Equal(nameof(FirmwareVersion.Version), Assert.Single(taken.Errors).Code);
    }

    [Fact]
    public async Task Remove_soft_deletes_and_version_text_can_be_reused()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CreateModelAsync(dispatcher);
        Guid id = await AddAsync(dispatcher, manufacturer, model, "3.0");

        ErrorOr<RemoveFirmwareVersionCommandResponse> removed = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new RemoveFirmwareVersionCommand(manufacturer, model, new FirmwareVersionId(id)));
        Assert.False(removed.IsError, removed.IsError ? removed.FirstError.Description : string.Empty);

        Assert.Empty(await ListAsync(dispatcher, manufacturer, model));

        using IServiceScope reading = factory.Services.CreateScope();
        using DbConnection connection = await reading.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM dm.firmware_version WHERE id = @id AND deleted_at_utc IS NOT NULL";
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = id;
        command.Parameters.Add(parameter);
        long softDeleted = Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
        Assert.Equal(1L, softDeleted);

        Guid reused = await AddAsync(dispatcher, manufacturer, model, "3.0");
        Assert.NotEqual(id, reused);
    }

    [Fact]
    public async Task Removing_unknown_version_is_not_found()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CreateModelAsync(dispatcher);

        ErrorOr<RemoveFirmwareVersionCommandResponse> removed = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value,
            new RemoveFirmwareVersionCommand(manufacturer, model, new FirmwareVersionId(Guid.CreateVersion7())));

        Assert.Equal(ErrorType.NotFound, removed.FirstError.Type);
    }

    [Fact]
    public async Task Removing_model_raises_removal_per_version()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CreateModelAsync(dispatcher);
        Guid first = await AddAsync(dispatcher, manufacturer, model, "1.0");
        Guid second = await AddAsync(dispatcher, manufacturer, model, "2.0");

        ErrorOr<RemoveDeviceModelCommandResponse> removed = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new RemoveDeviceModelCommand(manufacturer, model));
        Assert.False(removed.IsError, removed.IsError ? removed.FirstError.Description : string.Empty);

        IReadOnlyList<OutboxMessage> rows = await ReadRowsAsync("dm.firmware-version.removed.v1", model.Value.ToString());
        Assert.Equal(2, rows.Count);
        Assert.Single(rows, row => row.Content.Contains(first.ToString(), StringComparison.OrdinalIgnoreCase));
        Assert.Single(rows, row => row.Content.Contains(second.ToString(), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Deleting_manufacturer_raises_removal_per_version()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CreateModelAsync(dispatcher);
        await AddAsync(dispatcher, manufacturer, model, "1.0");
        await AddAsync(dispatcher, manufacturer, model, "2.0");

        ErrorOr<DeleteManufacturerCommandResponse> deleted = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new DeleteManufacturerCommand(manufacturer));
        Assert.False(deleted.IsError, deleted.IsError ? deleted.FirstError.Description : string.Empty);

        Assert.Equal(2, (await ReadRowsAsync("dm.firmware-version.removed.v1", model.Value.ToString())).Count);
    }

    [Fact]
    public async Task List_orders_by_release_date_desc_then_version()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CreateModelAsync(dispatcher);
        await AddAsync(dispatcher, manufacturer, model, "undated-b");
        await AddAsync(dispatcher, manufacturer, model, "old", new DateOnly(2025, 1, 1));
        await AddAsync(dispatcher, manufacturer, model, "undated-a");
        await AddAsync(dispatcher, manufacturer, model, "new-b", new DateOnly(2026, 6, 1));
        await AddAsync(dispatcher, manufacturer, model, "new-a", new DateOnly(2026, 6, 1));

        IReadOnlyList<FirmwareVersionListItem> list = await ListAsync(dispatcher, manufacturer, model);

        Assert.Equal(["new-a", "new-b", "old", "undated-a", "undated-b"], list.Select(item => item.Version));
    }

    [Fact]
    public async Task List_under_the_wrong_manufacturer_is_empty()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CreateModelAsync(dispatcher);
        (ManufacturerId other, _) = await CreateModelAsync(dispatcher);
        await AddAsync(dispatcher, manufacturer, model, "1.0");

        Assert.Empty(await ListAsync(dispatcher, other, model));
    }

    [Fact]
    public async Task Commands_publish_events()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (ManufacturerId manufacturer, DeviceModelInternalId model) = await CreateModelAsync(dispatcher);
        string added = $"added-{Guid.CreateVersion7()}";
        string renamed = $"renamed-{Guid.CreateVersion7()}";

        Guid id = await AddAsync(dispatcher, manufacturer, model, $"  {added} ");
        OutboxMessage addedRow = Assert.Single(await ReadRowsAsync("dm.firmware-version.added.v1", id.ToString()));
        Assert.Contains($"\"{added}\"", addedRow.Content, StringComparison.Ordinal);
        Assert.Contains(model.Value.ToString(), addedRow.Content, StringComparison.OrdinalIgnoreCase);

        Assert.False((await UpdateTextAsync(dispatcher, manufacturer, model, id, $" {renamed}")).IsError);
        OutboxMessage updatedRow = Assert.Single(await ReadRowsAsync("dm.firmware-version.updated.v1", id.ToString()));
        Assert.Contains($"\"{renamed}\"", updatedRow.Content, StringComparison.Ordinal);

        Assert.False((await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new RemoveFirmwareVersionCommand(manufacturer, model, new FirmwareVersionId(id)))).IsError);
        OutboxMessage removedRow = Assert.Single(await ReadRowsAsync("dm.firmware-version.removed.v1", id.ToString()));
        Assert.Contains(model.Value.ToString(), removedRow.Content, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<IReadOnlyList<OutboxMessage>> ReadRowsAsync(string type, string contains)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceManagementDbContext context = scope.ServiceProvider.GetRequiredService<IDeviceManagementDbContext>();

        List<OutboxMessage> rows = await context.Set<OutboxMessage>().AsNoTracking()
            .Where(message => message.Type == type)
            .ToListAsync();

        return [.. rows.Where(row => row.Content.Contains(contains, StringComparison.OrdinalIgnoreCase))];
    }

    private static async Task<(ManufacturerId Manufacturer, DeviceModelInternalId Model)> CreateModelAsync(ISerginDispatcher dispatcher)
    {
        ErrorOr<CreateManufacturerCommandResponse> created = await dispatcher.SendAsync(
            new CreateManufacturerCommand(new ManufacturerName($"manufacturer-{Guid.CreateVersion7()}"), Address: null));
        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);

        ManufacturerId manufacturer = new(created.Value.Id);

        return (manufacturer, await AddModelAsync(dispatcher, manufacturer));
    }

    private static async Task<DeviceModelInternalId> AddModelAsync(ISerginDispatcher dispatcher, ManufacturerId manufacturer)
    {
        ErrorOr<AddDeviceModelCommandResponse> added = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new AddDeviceModelCommand(manufacturer, new DeviceModelName($"model-{Guid.CreateVersion7()}")));
        Assert.False(added.IsError, added.IsError ? added.FirstError.Description : string.Empty);

        return new DeviceModelInternalId(added.Value.Id);
    }

    private static Task<ErrorOr<AddFirmwareVersionCommandResponse>> TryAddAsync(
        ISerginDispatcher dispatcher,
        ManufacturerId manufacturer,
        DeviceModelInternalId model,
        string version,
        DateOnly? releaseDate = null,
        string? note = null) =>
        dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value,
            new AddFirmwareVersionCommand(
                manufacturer, model, new FirmwareVersionText(version), releaseDate, note is null ? null : new FirmwareVersionNote(note)));

    private static async Task<Guid> AddAsync(
        ISerginDispatcher dispatcher,
        ManufacturerId manufacturer,
        DeviceModelInternalId model,
        string version,
        DateOnly? releaseDate = null,
        string? note = null)
    {
        ErrorOr<AddFirmwareVersionCommandResponse> added = await TryAddAsync(dispatcher, manufacturer, model, version, releaseDate, note);
        Assert.False(added.IsError, added.IsError ? added.FirstError.Description : string.Empty);

        return added.Value.Id;
    }

    private static Task<ErrorOr<UpdateFirmwareVersionCommandResponse>> UpdateTextAsync(
        ISerginDispatcher dispatcher, ManufacturerId manufacturer, DeviceModelInternalId model, Guid id, string version) =>
        dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value,
            new UpdateFirmwareVersionCommand(
                manufacturer, model, new FirmwareVersionId(id), new FirmwareVersionText(version), ReleaseDate: null, Note: null));

    private static async Task<IReadOnlyList<FirmwareVersionListItem>> ListAsync(
        ISerginDispatcher dispatcher, ManufacturerId manufacturer, DeviceModelInternalId model)
    {
        ErrorOr<IReadOnlyList<FirmwareVersionListItem>> list =
            await dispatcher.SendAsync(new GetFirmwareVersionListQueryCommand(manufacturer, model));
        Assert.False(list.IsError, list.IsError ? list.FirstError.Description : string.Empty);

        return list.Value;
    }
}
