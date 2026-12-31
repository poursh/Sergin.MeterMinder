using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Commands.GetAll;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.Manufacturers.DeviceModels;

/// <summary>
/// The list of every live device model across manufacturers (what Device Communication's sync copies): each item names its
/// manufacturer; removed models and the models of a deleted manufacturer are left out; only declared sorts pass.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class AllDeviceModelsQueryTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task GetAllDeviceModels_ListsLiveModelsAcrossManufacturers()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string tag = Guid.CreateVersion7().ToString("N");
        (ManufacturerId firstMaker, string firstMakerName) = await CreateManufacturerAsync(dispatcher);
        (ManufacturerId secondMaker, string secondMakerName) = await CreateManufacturerAsync(dispatcher);
        DeviceModelInternalId first = await AddDeviceModelAsync(dispatcher, firstMaker, $"model-a-{tag}");
        DeviceModelInternalId second = await AddDeviceModelAsync(dispatcher, secondMaker, $"model-b-{tag}");

        IReadOnlyCollection<GetAllDeviceModelsListItem> items = await ListAsync(dispatcher, tag);

        Assert.Equal(2, items.Count);
        GetAllDeviceModelsListItem a = Assert.Single(items, item => item.Id == first.Value);
        Assert.Equal(firstMaker.Value, a.ManufacturerId);
        Assert.Equal(firstMakerName, a.ManufacturerName);
        GetAllDeviceModelsListItem b = Assert.Single(items, item => item.Id == second.Value);
        Assert.Equal(secondMaker.Value, b.ManufacturerId);
        Assert.Equal(secondMakerName, b.ManufacturerName);
    }

    [Fact]
    public async Task GetAllDeviceModels_LeavesOutRemovedModelsAndDeletedManufacturers()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string tag = Guid.CreateVersion7().ToString("N");
        (ManufacturerId kept, _) = await CreateManufacturerAsync(dispatcher);
        (ManufacturerId deleted, _) = await CreateManufacturerAsync(dispatcher);
        DeviceModelInternalId live = await AddDeviceModelAsync(dispatcher, kept, $"model-live-{tag}");
        DeviceModelInternalId removed = await AddDeviceModelAsync(dispatcher, kept, $"model-removed-{tag}");
        await AddDeviceModelAsync(dispatcher, deleted, $"model-gone-{tag}");

        ErrorOr<RemoveDeviceModelCommandResponse> removal = await dispatcher.SendAtManufacturerVersionAsync(
            kept.Value, new RemoveDeviceModelCommand(kept, removed));
        Assert.False(removal.IsError, removal.IsError ? removal.FirstError.Description : string.Empty);
        ErrorOr<DeleteManufacturerCommandResponse> deletion = await dispatcher.SendAtManufacturerVersionAsync(
            deleted.Value, new DeleteManufacturerCommand(deleted));
        Assert.False(deletion.IsError, deletion.IsError ? deletion.FirstError.Description : string.Empty);

        IReadOnlyCollection<GetAllDeviceModelsListItem> items = await ListAsync(dispatcher, tag);

        GetAllDeviceModelsListItem only = Assert.Single(items);
        Assert.Equal(live.Value, only.Id);
    }

    [Fact]
    public async Task GetAllDeviceModels_RefusesAnUnknownSort()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        ErrorOr<ListQueryResponse<GetAllDeviceModelsListItem>> result = await dispatcher.SendAsync(
            new GetAllDeviceModelsQueryCommand(Paggination.Create(10, 1), sorting: Sorting.Create("""[{"id":"deviceCount","desc":false}]""")));

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("Sorting", result.FirstError.Code);
    }

    [Fact]
    public async Task GetAllDeviceModels_WithoutManufacturerRead_IsForbidden()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = ClaimsPrincipalUserContext.Create(null);
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        ErrorOr<ListQueryResponse<GetAllDeviceModelsListItem>> result =
            await dispatcher.SendAsync(new GetAllDeviceModelsQueryCommand(Paggination.Create(10, 1)));

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Forbidden, result.FirstError.Type);
    }

    private static async Task<IReadOnlyCollection<GetAllDeviceModelsListItem>> ListAsync(ISerginDispatcher dispatcher, string term)
    {
        ErrorOr<ListQueryResponse<GetAllDeviceModelsListItem>> result =
            await dispatcher.SendAsync(new GetAllDeviceModelsQueryCommand(Paggination.Create(50, 1), new Term(term)));

        Assert.False(result.IsError, result.IsError ? result.FirstError.Description : string.Empty);
        return result.Value.Data;
    }

    private static async Task<(ManufacturerId Id, string Name)> CreateManufacturerAsync(ISerginDispatcher dispatcher)
    {
        string name = $"manufacturer-{Guid.CreateVersion7()}";
        ErrorOr<CreateManufacturerCommandResponse> created =
            await dispatcher.SendAsync(new CreateManufacturerCommand(new ManufacturerName(name), Address: null));

        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);
        return (new ManufacturerId(created.Value.Id), name);
    }

    private static async Task<DeviceModelInternalId> AddDeviceModelAsync(ISerginDispatcher dispatcher, ManufacturerId manufacturerId, string name)
    {
        ErrorOr<AddDeviceModelCommandResponse> added = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturerId.Value, new AddDeviceModelCommand(manufacturerId, new DeviceModelName(name)));

        Assert.False(added.IsError, added.IsError ? added.FirstError.Description : string.Empty);
        return new DeviceModelInternalId(added.Value.Id);
    }
}
