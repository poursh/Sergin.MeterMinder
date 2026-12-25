using System.Data.Common;
using Dapper;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Commands.GetAll;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.DeviceManagement.Infrastructure.Data;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.MeterMinder.IntegrationTests.All.Lists;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Events.Integration;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceManagement;

/// <summary>
/// A device model says whether its devices are meters or gateways. The kind is chosen when the model is added, stored as
/// lower-case text in dm.device_model.kind, and read back by the model and device queries and the added event.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceKindTests(SerginWebApiFactory<Program> factory)
{
    [Theory]
    [InlineData(DeviceKind.Meter, "meter")]
    [InlineData(DeviceKind.Gateway, "gateway")]
    public async Task Added_model_keeps_its_kind(DeviceKind kind, string stored)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        ManufacturerId manufacturer = await CatalogSeed.ManufacturerAsync(dispatcher, $"maker-{marker}");

        DeviceModelInternalId model = await AddModelAsync(dispatcher, manufacturer, $"model-{marker}", kind);

        Assert.Equal(kind, (await GetModelAsync(dispatcher, manufacturer, model)).Kind);
        ErrorOr<ListQueryResponse<GetDeviceModelListItem>> list =
            await dispatcher.SendAsync(new GetDeviceModelListQueryCommand(manufacturer, Paggination.Create(10, 1)));
        Assert.Equal(kind, Assert.Single(list.Value.Data).Kind);
        ErrorOr<ListQueryResponse<GetAllDeviceModelsListItem>> all =
            await dispatcher.SendAsync(new GetAllDeviceModelsQueryCommand(Paggination.Create(10, 1), new Term(marker)));
        Assert.Equal(kind, Assert.Single(all.Value.Data).Kind);

        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        Assert.Equal(stored, await connection.QuerySingleAsync<string>("SELECT kind FROM dm.device_model WHERE id = @Id", new { Id = model.Value }));
    }

    [Fact]
    public async Task Existing_models_are_meters()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        ManufacturerId manufacturer = await CatalogSeed.ManufacturerAsync(dispatcher, $"maker-{marker}");
        DeviceModelInternalId model = new(Guid.CreateVersion7());

        // A row written without the column, as every row was before it existed.
        using (DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync())
        {
            await connection.ExecuteAsync(
                "INSERT INTO dm.device_model (id, manufacturer_id, name, created_at_utc, created_by) "
                + "VALUES (@Id, @Manufacturer, @Name, now(), @By)",
                new { Id = model.Value, Manufacturer = manufacturer.Value, Name = $"model-{marker}", By = Guid.CreateVersion7() });
        }

        Assert.Equal(DeviceKind.Meter, (await GetModelAsync(dispatcher, manufacturer, model)).Kind);
    }

    [Fact]
    public async Task Added_event_carries_kind()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        ManufacturerId manufacturer = await CatalogSeed.ManufacturerAsync(dispatcher, $"maker-{marker}");

        DeviceModelInternalId model = await AddModelAsync(dispatcher, manufacturer, $"model-{marker}", DeviceKind.Gateway);

        IDeviceManagementDbContext context = scope.ServiceProvider.GetRequiredService<IDeviceManagementDbContext>();
        List<OutboxMessage> rows = await context.Set<OutboxMessage>().AsNoTracking()
            .Where(message => message.Type == "dm.device-model.added.v1")
            .ToListAsync();
        OutboxMessage row = Assert.Single(rows, candidate => candidate.Content.Contains(model.Value.ToString(), StringComparison.OrdinalIgnoreCase));
        DeviceModelAddedIntegrationEvent added = Assert.IsType<DeviceModelAddedIntegrationEvent>(
            scope.ServiceProvider.GetRequiredService<IIntegrationEventSerializer>().Deserialize(row.Type, row.Content));
        Assert.Equal("gateway", added.Kind);
    }

    [Fact]
    public void Event_without_kind_reads_as_meter()
    {
        const string stored =
            """
            {"id":"019a0000-0000-7000-8000-000000000001","occurredOnUtc":"2026-12-01T10:00:00Z",
             "deviceModelId":"019a0000-0000-7000-8000-000000000002","manufacturerId":"019a0000-0000-7000-8000-000000000003",
             "name":"XYZ-1","manufacturerName":"ACME"}
            """;

        DeviceModelAddedIntegrationEvent added = Assert.IsType<DeviceModelAddedIntegrationEvent>(
            factory.Services.GetRequiredService<IIntegrationEventSerializer>().Deserialize("dm.device-model.added.v1", stored));

        Assert.Equal("meter", added.Kind);
    }

    [Fact]
    public async Task Device_list_shows_and_filters_by_kind()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        ManufacturerId manufacturer = await CatalogSeed.ManufacturerAsync(dispatcher, $"maker-{marker}");
        DeviceModelInternalId meterModel = await AddModelAsync(dispatcher, manufacturer, $"meter-{marker}", DeviceKind.Meter);
        DeviceModelInternalId gatewayModel = await AddModelAsync(dispatcher, manufacturer, $"gateway-{marker}", DeviceKind.Gateway);
        Guid meter = await CatalogSeed.DeviceAsync(dispatcher, $"{marker}-meter", meterModel);
        Guid gateway = await CatalogSeed.DeviceAsync(dispatcher, $"{marker}-gateway", gatewayModel);

        IReadOnlyCollection<GetDeviceListItem> all = await ListDevicesAsync(dispatcher, marker, filtering: null);
        IReadOnlyCollection<GetDeviceListItem> gateways = await ListDevicesAsync(
            dispatcher, marker, Filtering.Create($$"""[{"id":"{{DeviceListFields.Kind}}","value":"gateway","mode":"equals"}]"""));

        Assert.Equal(DeviceKind.Meter, Assert.Single(all, item => item.Id == meter).Kind);
        Assert.Equal(DeviceKind.Gateway, Assert.Single(all, item => item.Id == gateway).Kind);
        Assert.Equal(gateway, Assert.Single(gateways).Id);
        ErrorOr<DeviceQueryResponse> detail = await dispatcher.SendAsync(new GetDeviceByIdQueryCommand(new DeviceIntenralId(gateway)));
        Assert.Equal(DeviceKind.Gateway, detail.Value.Kind);
    }

    [Fact]
    public async Task Unknown_kind_is_refused()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        ManufacturerId manufacturer = await CatalogSeed.ManufacturerAsync(dispatcher, $"maker-{marker}");

        ErrorOr<AddDeviceModelCommandResponse> added = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new AddDeviceModelCommand(manufacturer, new DeviceModelName($"model-{marker}"), (DeviceKind)9));

        Assert.True(added.IsError);
        Assert.Equal(ErrorType.Validation, added.FirstError.Type);
        Assert.Equal(nameof(AddDeviceModelCommand.Kind), added.FirstError.Code);
    }

    private static async Task<DeviceModelInternalId> AddModelAsync(
        ISerginDispatcher dispatcher, ManufacturerId manufacturer, string name, DeviceKind kind)
    {
        ErrorOr<AddDeviceModelCommandResponse> added = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new AddDeviceModelCommand(manufacturer, new DeviceModelName(name), kind));
        Assert.False(added.IsError, added.IsError ? added.FirstError.Description : string.Empty);

        return new DeviceModelInternalId(added.Value.Id);
    }

    private static async Task<DeviceModelQueryResponse> GetModelAsync(
        ISerginDispatcher dispatcher, ManufacturerId manufacturer, DeviceModelInternalId model)
    {
        ErrorOr<DeviceModelQueryResponse> detail = await dispatcher.SendAsync(new GetDeviceModelByIdQueryCommand(manufacturer, model));
        Assert.False(detail.IsError, detail.IsError ? detail.FirstError.Description : string.Empty);

        return detail.Value;
    }

    private static async Task<IReadOnlyCollection<GetDeviceListItem>> ListDevicesAsync(
        ISerginDispatcher dispatcher, string term, Filtering? filtering)
    {
        ErrorOr<ListQueryResponse<GetDeviceListItem>> list = await dispatcher.SendAsync(
            new GetDeviceListQueryCommand(Paggination.Create(10, 1), new Term(term), filtering));
        Assert.False(list.IsError, list.IsError ? list.FirstError.Description : string.Empty);

        return list.Value.Data;
    }
}
