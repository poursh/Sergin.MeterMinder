using System.Data.Common;
using Dapper;
using ErrorOr;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetGatewayMeters;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.RegisterUnderGateway;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.UnregisterFromGateway;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.DeviceManagement.Infrastructure.Data;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.MeterMinder.IntegrationTests.All.Lists;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Events.Integration;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceManagement;

/// <summary>
/// A meter may be registered under one gateway, kept as dm.device.gateway_id on the meter. The checks that refuse a change
/// look in every scope; what a caller is told stays inside the caller's reach.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceGatewayTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task Register_links_meter_and_publishes()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);

        AssertSucceeded(await RegisterAsync(meter, gateway));

        DeviceQueryResponse detail = await GetAsync(meter);
        Assert.Equal(gateway, detail.GatewayId);
        Assert.Equal(catalog.IdText("gateway"), detail.GatewayDeviceId);

        IReadOnlyCollection<GetDeviceListItem> list = await ListAsync(catalog);
        GetDeviceListItem item = Assert.Single(list, candidate => candidate.Id == meter);
        Assert.Equal(gateway, item.GatewayId);
        Assert.Equal(catalog.IdText("gateway"), item.GatewayDeviceId);
        Assert.Null(Assert.Single(list, candidate => candidate.Id == gateway).GatewayId);

        DeviceGatewaySetIntegrationEvent published = Assert.Single(await PublishedAsync(meter));
        Assert.Equal(gateway, published.GatewayId);

        // The same link again is no change: nothing more is published.
        AssertSucceeded(await RegisterAsync(meter, gateway));
        Assert.Single(await PublishedAsync(meter));
    }

    [Fact]
    public async Task Target_that_is_a_meter_is_refused()
    {
        Catalog catalog = await CatalogAsync();
        Guid other = await DeviceAsync(catalog, "other", catalog.MeterModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);

        AssertRefused(await RegisterAsync(meter, other), "This device is not a gateway.");

        Assert.Null((await GetAsync(meter)).GatewayId);
    }

    [Fact]
    public async Task Gateway_under_gateway_is_refused()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid other = await DeviceAsync(catalog, "other", catalog.GatewayModel);

        AssertRefused(await RegisterAsync(other, gateway), "A gateway cannot be registered under a gateway.");
        AssertRefused(await RegisterAsync(gateway, gateway), "A gateway cannot be registered under a gateway.");

        Assert.Null((await GetAsync(other)).GatewayId);
    }

    [Fact]
    public async Task Meter_under_another_gateway_is_refused_naming_it()
    {
        Catalog catalog = await CatalogAsync();
        Guid first = await DeviceAsync(catalog, "first", catalog.GatewayModel);
        Guid second = await DeviceAsync(catalog, "second", catalog.GatewayModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);
        AssertSucceeded(await RegisterAsync(meter, first));

        AssertRefused(
            await RegisterAsync(meter, second),
            $"This meter is already registered under {catalog.IdText("first")}. Unregister it first.");

        Assert.Equal(first, (await GetAsync(meter)).GatewayId);
    }

    [Fact]
    public async Task Gateway_outside_the_current_scope_is_refused_as_not_found()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel, tree.South);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel, tree.North);

        ErrorOr<RegisterDeviceUnderGatewayCommandResponse> hiddenGateway = await RegisterAsync(meter, gateway, tree.North);
        ErrorOr<RegisterDeviceUnderGatewayCommandResponse> hiddenMeter = await RegisterAsync(meter, gateway, tree.South);

        Assert.Equal(ErrorType.NotFound, hiddenGateway.FirstError.Type);
        Assert.Equal(ErrorType.NotFound, hiddenMeter.FirstError.Type);
        Assert.Null((await GetAsync(meter)).GatewayId);
    }

    [Fact]
    public async Task Gateway_in_another_scope_is_not_named()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Catalog catalog = await CatalogAsync();
        Guid hidden = await DeviceAsync(catalog, "hidden", catalog.GatewayModel, tree.South);
        Guid visible = await DeviceAsync(catalog, "visible", catalog.GatewayModel, tree.North);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel, tree.North);
        AssertSucceeded(await RegisterAsync(meter, hidden, tree.Company));

        AssertRefused(
            await RegisterAsync(meter, visible, tree.North),
            "This meter is already registered under a gateway you cannot see from here. Unregister it first.");

        // The link itself still shows, so the meter does not look free.
        DeviceQueryResponse detail = await GetAsync(meter, tree.North);
        Assert.Equal(hidden, detail.GatewayId);
        Assert.Null(detail.GatewayDeviceId);
        GetDeviceListItem item = Assert.Single(await ListAsync(catalog, tree.North), candidate => candidate.Id == meter);
        Assert.Equal(hidden, item.GatewayId);
        Assert.Null(item.GatewayDeviceId);

        AssertSucceeded(await UnregisterAsync(meter, tree.North));
        Assert.Null((await GetAsync(meter)).GatewayId);
    }

    [Fact]
    public async Task Delete_gateway_with_meter_in_other_scope_is_refused_with_count()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel, tree.North);
        Guid first = await DeviceAsync(catalog, "first", catalog.MeterModel, tree.South);
        Guid second = await DeviceAsync(catalog, "second", catalog.MeterModel, tree.South);
        AssertSucceeded(await RegisterAsync(first, gateway, tree.Company));
        AssertSucceeded(await RegisterAsync(second, gateway, tree.Company));

        AssertRefused(
            await DeleteAsync(gateway, tree.North),
            "2 meters are registered under this gateway. Unregister them first.");

        // From a scope that does not reach the gateway, neither it nor its count is given away.
        Assert.Equal(ErrorType.NotFound, (await DeleteAsync(gateway, tree.South)).FirstError.Type);
        Assert.Equal(gateway, (await GetAsync(gateway)).Id);
    }

    [Fact]
    public async Task Deleted_meter_no_longer_blocks_delete()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);
        AssertSucceeded(await RegisterAsync(meter, gateway));
        AssertRefused(
            await DeleteAsync(gateway), "1 meters are registered under this gateway. Unregister them first.");

        AssertSucceeded(await DeleteAsync(meter));

        AssertSucceeded(await DeleteAsync(gateway));
    }

    [Fact]
    public async Task Meter_under_a_deleted_gateway_does_not_name_it_and_can_leave()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);
        AssertSucceeded(await RegisterAsync(meter, gateway));

        // What a register and a delete of the gateway at the same moment can leave behind.
        await ExecuteAsync("UPDATE dm.device SET deleted_at_utc = now(), deleted_by = created_by WHERE id = @Id", new { Id = gateway });

        DeviceQueryResponse detail = await GetAsync(meter);
        Assert.Equal(gateway, detail.GatewayId);
        Assert.Null(detail.GatewayDeviceId);

        AssertSucceeded(await UnregisterAsync(meter));
        Assert.Null((await GetAsync(meter)).GatewayId);
    }

    [Fact]
    public async Task Device_with_meters_is_not_deleted_whatever_its_kind()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);
        AssertSucceeded(await RegisterAsync(meter, gateway));

        // What a register and a model change of the gateway at the same moment can leave behind.
        await ExecuteAsync(
            "UPDATE dm.device SET device_model_id = @Model WHERE id = @Id", new { Id = gateway, Model = catalog.MeterModel.Value });

        AssertRefused(
            await DeleteAsync(gateway), "1 meters are registered under this gateway. Unregister them first.");
    }

    [Fact]
    public async Task Gateway_with_meters_cannot_take_a_meter_model()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel, tree.North);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel, tree.South);
        AssertSucceeded(await RegisterAsync(meter, gateway, tree.Company));

        AssertRefused(
            await UpdateAsync(catalog, gateway, "gateway", catalog.MeterModel, tree.North),
            "1 meters are registered under this gateway. Unregister them first.");

        // Another gateway model, or another device id, changes no kind.
        DeviceModelInternalId otherGatewayModel = await ModelAsync(catalog, "gateway-2", DeviceKind.Gateway);
        AssertSucceeded(await UpdateAsync(catalog, gateway, "renamed", otherGatewayModel, tree.North));

        AssertSucceeded(await UnregisterAsync(meter));
        AssertSucceeded(await UpdateAsync(catalog, gateway, "renamed", catalog.MeterModel, tree.North));
    }

    [Fact]
    public async Task Registered_meter_cannot_take_a_gateway_model()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);
        AssertSucceeded(await RegisterAsync(meter, gateway));

        AssertRefused(
            await UpdateAsync(catalog, meter, "meter", catalog.GatewayModel),
            $"This meter is already registered under {catalog.IdText("gateway")}. Unregister it first.");

        // Another meter model keeps the link.
        DeviceModelInternalId otherMeterModel = await ModelAsync(catalog, "meter-2", DeviceKind.Meter);
        AssertSucceeded(await UpdateAsync(catalog, meter, "meter", otherMeterModel));
        Assert.Equal(gateway, (await GetAsync(meter)).GatewayId);

        AssertSucceeded(await UnregisterAsync(meter));
        AssertSucceeded(await UpdateAsync(catalog, meter, "meter", catalog.GatewayModel));
    }

    [Fact]
    public async Task Unregister_clears_and_publishes_null()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);
        AssertSucceeded(await RegisterAsync(meter, gateway));

        AssertSucceeded(await UnregisterAsync(meter));

        DeviceQueryResponse detail = await GetAsync(meter);
        Assert.Null(detail.GatewayId);
        Assert.Null(detail.GatewayDeviceId);
        IReadOnlyList<DeviceGatewaySetIntegrationEvent> published = await PublishedAsync(meter);
        Assert.Equal([gateway, null], published.OrderBy(message => message.OccurredOnUtc).Select(message => message.GatewayId));
    }

    [Fact]
    public async Task Unregister_of_unregistered_meter_publishes_nothing()
    {
        Catalog catalog = await CatalogAsync();
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);

        AssertSucceeded(await UnregisterAsync(meter));

        Assert.Empty(await PublishedAsync(meter));
    }

    [Fact]
    public async Task Gateway_meters_query_counts_other_scopes()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel, tree.North);
        Guid near = await DeviceAsync(catalog, "near", catalog.MeterModel, tree.Feeder1);
        Guid far = await DeviceAsync(catalog, "far", catalog.MeterModel, tree.South);
        Guid deletedNear = await DeviceAsync(catalog, "deleted-near", catalog.MeterModel, tree.Feeder1);
        Guid deletedFar = await DeviceAsync(catalog, "deleted-far", catalog.MeterModel, tree.South);
        await DeviceAsync(catalog, "free", catalog.MeterModel, tree.Feeder1);

        foreach (Guid meter in new[] { near, far, deletedNear, deletedFar })
        {
            AssertSucceeded(await RegisterAsync(meter, gateway, tree.Company));
        }

        AssertSucceeded(await DeleteAsync(deletedNear));
        AssertSucceeded(await DeleteAsync(deletedFar));

        GatewayMetersResponse response = (await GatewayMetersAsync(gateway, tree.North)).Value;

        GatewayMeterItem item = Assert.Single(response.Meters);
        Assert.Equal(near, item.Id);
        Assert.Equal(catalog.IdText("near"), item.DeviceId);
        Assert.Equal(catalog.ModelName("meter"), item.DeviceModelName);
        Assert.EndsWith(" / North Region / Feeder 1", item.ScopePath, StringComparison.Ordinal);
        Assert.StartsWith("Company ", item.ScopePath, StringComparison.Ordinal);
        Assert.Equal((await VersionAsync(near)).Value, item.Version);
        Assert.Equal(1, response.InOtherScopes);

        Assert.Equal(0, (await GatewayMetersAsync(gateway, tree.Company)).Value.InOtherScopes);
        Assert.Equal(ErrorType.NotFound, (await GatewayMetersAsync(gateway, tree.South)).FirstError.Type);
    }

    [Fact]
    public async Task Device_list_filters_by_being_under_a_gateway()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel, tree.North);
        Guid hiddenGateway = await DeviceAsync(catalog, "hidden", catalog.GatewayModel, tree.South);
        Guid free = await DeviceAsync(catalog, "free", catalog.MeterModel, tree.North);
        Guid under = await DeviceAsync(catalog, "under", catalog.MeterModel, tree.North);
        Guid underHidden = await DeviceAsync(catalog, "under-hidden", catalog.MeterModel, tree.North);
        AssertSucceeded(await RegisterAsync(under, gateway, tree.Company));
        AssertSucceeded(await RegisterAsync(underHidden, hiddenGateway, tree.Company));

        IReadOnlyCollection<GetDeviceListItem> none = await ListAsync(catalog, tree.North, UnderGateway("false"));
        IReadOnlyCollection<GetDeviceListItem> some = await ListAsync(catalog, tree.North, UnderGateway("true"));

        Assert.Equal(new[] { gateway, free }.Order(), none.Select(item => item.Id).Order());

        // A meter under a gateway that cannot be seen from here is not free either.
        Assert.Equal(new[] { under, underHidden }.Order(), some.Select(item => item.Id).Order());
    }

    [Fact]
    public async Task Second_register_with_old_version_is_a_conflict()
    {
        Catalog catalog = await CatalogAsync();
        Guid first = await DeviceAsync(catalog, "first", catalog.GatewayModel);
        Guid second = await DeviceAsync(catalog, "second", catalog.GatewayModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);
        RowVersion loaded = await VersionAsync(meter);

        AssertSucceeded(await SendAsync(RegisterCommand(meter, first), version: loaded));
        ErrorOr<RegisterDeviceUnderGatewayCommandResponse> late = await SendAsync(RegisterCommand(meter, second), version: loaded);

        Assert.True(late.IsError);
        Assert.Equal(VersionErrors.Stale.Code, late.FirstError.Code);
        Assert.Equal(first, (await GetAsync(meter)).GatewayId);
        Assert.Single(await PublishedAsync(meter));
    }

    [Fact]
    public async Task Database_refuses_to_drop_the_row_of_a_gateway_in_use()
    {
        Catalog catalog = await CatalogAsync();
        Guid gateway = await DeviceAsync(catalog, "gateway", catalog.GatewayModel);
        Guid meter = await DeviceAsync(catalog, "meter", catalog.MeterModel);
        AssertSucceeded(await RegisterAsync(meter, gateway));

        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await Assert.ThrowsAnyAsync<DbException>(() => connection.ExecuteAsync("DELETE FROM dm.device WHERE id = @Id", new { Id = gateway }));
        Assert.Equal(1, await connection.QuerySingleAsync<int>(
            "SELECT count(*)::int FROM pg_indexes WHERE schemaname = 'dm' AND indexname = 'ix_device_gateway_id'"));
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        Assert.Equal(1, await connection.ExecuteAsync(sql, parameters));
    }

    private static RegisterDeviceUnderGatewayCommand RegisterCommand(Guid meter, Guid gateway) =>
        new(new DeviceIntenralId(meter), new DeviceIntenralId(gateway));

    private Task<ErrorOr<RegisterDeviceUnderGatewayCommandResponse>> RegisterAsync(Guid meter, Guid gateway, Guid? scopeId = null) =>
        SendAtVersionAsync(meter, RegisterCommand(meter, gateway), scopeId);

    private Task<ErrorOr<UnregisterDeviceFromGatewayCommandResponse>> UnregisterAsync(Guid meter, Guid? scopeId = null) =>
        SendAtVersionAsync(meter, new UnregisterDeviceFromGatewayCommand(new DeviceIntenralId(meter)), scopeId);

    private Task<ErrorOr<DeleteDeviceCommandResponse>> DeleteAsync(Guid device, Guid? scopeId = null) =>
        SendAtVersionAsync(device, new DeleteDeviceCommand(new DeviceIntenralId(device)), scopeId);

    private Task<ErrorOr<UpdateDeviceCommandResponse>> UpdateAsync(
        Catalog catalog, Guid device, string name, DeviceModelInternalId model, Guid? scopeId = null) =>
        SendAtVersionAsync(
            device, new UpdateDeviceCommand(new DeviceIntenralId(device), new DeviceId(catalog.IdText(name)), model), scopeId);

    private Task<ErrorOr<GatewayMetersResponse>> GatewayMetersAsync(Guid gateway, Guid scopeId) =>
        SendAsync(new GetGatewayMetersQueryCommand(new DeviceIntenralId(gateway)), scopeId);

    private async Task<DeviceQueryResponse> GetAsync(Guid device, Guid? scopeId = null)
    {
        ErrorOr<DeviceQueryResponse> detail = await SendAsync(new GetDeviceByIdQueryCommand(new DeviceIntenralId(device)), scopeId);
        AssertSucceeded(detail);

        return detail.Value;
    }

    private async Task<IReadOnlyCollection<GetDeviceListItem>> ListAsync(
        Catalog catalog, Guid? scopeId = null, Filtering? filtering = null)
    {
        ErrorOr<ListQueryResponse<GetDeviceListItem>> list = await SendAsync(
            new GetDeviceListQueryCommand(Paggination.Create(10, 1), new Term(catalog.Marker), filtering), scopeId);
        AssertSucceeded(list);

        return list.Value.Data;
    }

    private static Filtering UnderGateway(string value) =>
        Filtering.Create($$"""[{"id":"{{DeviceListFields.UnderGateway}}","value":"{{value}}","mode":"equals"}]""");

    private async Task<RowVersion> VersionAsync(Guid device)
    {
        using IServiceScope circuit = Circuit(scopeId: null);
        ErrorOr<Versioned<DeviceQueryResponse>> loaded = await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendVersionedAsync(new GetDeviceByIdQueryCommand(new DeviceIntenralId(device)));
        AssertSucceeded(loaded);

        return loaded.Value.Version;
    }

    private async Task<ErrorOr<TResponse>> SendAtVersionAsync<TResponse>(
        Guid device, IRequest<ErrorOr<TResponse>> command, Guid? scopeId) =>
        await SendAsync(command, scopeId, await VersionAsync(device));

    private async Task<ErrorOr<TResponse>> SendAsync<TResponse>(
        IRequest<ErrorOr<TResponse>> request, Guid? scopeId = null, RowVersion? version = null)
    {
        using IServiceScope circuit = Circuit(scopeId);
        ISerginDispatcher dispatcher = circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        return version is null
            ? await dispatcher.SendAsync(request)
            : (await dispatcher.SendVersionedAsync(request, version)).Then(sent => sent.Value);
    }

    /// <summary>A scope standing in for a Blazor circuit of the development user, working in <paramref name="scopeId"/>.</summary>
    private IServiceScope Circuit(Guid? scopeId)
    {
        IServiceScope circuit = factory.Services.CreateScope();

        if (scopeId is { } id)
        {
            circuit.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(id);
        }

        return circuit;
    }

    private async Task<IReadOnlyList<DeviceGatewaySetIntegrationEvent>> PublishedAsync(Guid meter)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IIntegrationEventSerializer serializer = scope.ServiceProvider.GetRequiredService<IIntegrationEventSerializer>();
        List<OutboxMessage> rows = await scope.ServiceProvider.GetRequiredService<IDeviceManagementDbContext>()
            .Set<OutboxMessage>().AsNoTracking()
            .Where(message => message.Type == "dm.device.gateway-set.v1")
            .ToListAsync();

        return
        [
            .. rows.Select(row => Assert.IsType<DeviceGatewaySetIntegrationEvent>(serializer.Deserialize(row.Type, row.Content)))
                .Where(message => message.DeviceId == meter),
        ];
    }

    private async Task<Catalog> CatalogAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        string marker = CatalogSeed.Marker();
        ManufacturerId manufacturer = await CatalogSeed.ManufacturerAsync(
            scope.ServiceProvider.GetRequiredService<ISerginDispatcher>(), $"maker-{marker}");
        Catalog catalog = new(marker, manufacturer, new DeviceModelInternalId(Guid.Empty), new DeviceModelInternalId(Guid.Empty));

        return catalog with
        {
            MeterModel = await ModelAsync(catalog, "meter", DeviceKind.Meter),
            GatewayModel = await ModelAsync(catalog, "gateway", DeviceKind.Gateway),
        };
    }

    private async Task<DeviceModelInternalId> ModelAsync(Catalog catalog, string name, DeviceKind kind)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<AddDeviceModelCommandResponse> added = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendAtManufacturerVersionAsync(
                catalog.Manufacturer.Value,
                new AddDeviceModelCommand(catalog.Manufacturer, new DeviceModelName(catalog.ModelName(name)), kind));
        AssertSucceeded(added);

        return new DeviceModelInternalId(added.Value.Id);
    }

    private async Task<Guid> DeviceAsync(Catalog catalog, string name, DeviceModelInternalId model, Guid? scopeId = null)
    {
        ErrorOr<CreateDeviceCommandResponse> created =
            await SendAsync(new CreateDeviceCommand(new DeviceId(catalog.IdText(name)), model), scopeId);
        AssertSucceeded(created);

        return created.Value.Id;
    }

    private static void AssertSucceeded<T>(ErrorOr<T> result) =>
        Assert.False(result.IsError, result.IsError ? result.FirstError.Description : string.Empty);

    private static void AssertRefused<T>(ErrorOr<T> result, string message)
    {
        Assert.True(result.IsError);
        Error error = Assert.Single(result.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(message, error.Description);
    }

    private sealed record Catalog(
        string Marker, ManufacturerId Manufacturer, DeviceModelInternalId MeterModel, DeviceModelInternalId GatewayModel)
    {
        public string IdText(string name) => $"{Marker}-{name}";

        public string ModelName(string name) => $"model-{name}-{Marker}";
    }
}
