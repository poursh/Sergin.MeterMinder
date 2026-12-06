using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.AddModelDefault;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetOne;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.RemoveModelDefault;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Errors;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.ConnectionSettingsAggregate.Components;

/// <summary>
/// The connection settings detail's model defaults (its entities slot): each model the record is the default for, with
/// a close to remove it, and a manufacturer-then-model picker to add one. The names come from DeviceManagement's catalog
/// through its Contracts queries (the Connector stores the model id alone): a model the catalog no longer lists, or one the
/// user may not read, shows by its id. Every add and remove is sent at the version the view holds, and the view reads the
/// record again afterwards, so a stale answer leaves it showing the current record.
/// </summary>
public sealed partial class ModelDefaultsSlot
{
    private const int CatalogPage = 1000;

    private readonly Dictionary<Guid, string> manufacturerNames = [];
    private readonly Dictionary<Guid, (string Manufacturer, string Model)> modelNames = [];
    private readonly Dictionary<Guid, Guid> manufacturerOfModel = [];
    private Guid? manufacturer;
    private Guid? modelToAdd;
    private bool busy;

    /// <summary>The detail view's context: the loaded record, the version it was loaded at and a way to reload it.</summary>
    [Parameter]
    public AggregateViewContext Context { get; set; } = default!;

    [Inject]
    private ISerginDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private IUiErrorPresenter ErrorPresenter { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private IReadOnlyCollection<Guid> Mapped => (Context.Record as ConnectionSettingsQueryResponse)?.DeviceModelIds ?? [];

    private IEnumerable<Guid> ModelsOfManufacturer =>
        manufacturerOfModel.Where(pair => pair.Value == manufacturer && !Mapped.Contains(pair.Key)).Select(pair => pair.Key);

    private ConnectionSettingsId Settings => new(Context.TargetIds[0]);

    protected override async Task OnInitializedAsync()
    {
        ErrorOr<ListQueryResponse<GetManufacturerListItem>> manufacturers =
            await Dispatcher.SendAsync(new GetManufacturerListQueryCommand(Paggination.Create(CatalogPage, 1)));

        if (manufacturers.IsError)
        {
            return;
        }

        foreach (GetManufacturerListItem item in manufacturers.Value.Data)
        {
            manufacturerNames[item.Id] = item.Name;
            ErrorOr<ListQueryResponse<GetDeviceModelListItem>> models =
                await Dispatcher.SendAsync(new GetDeviceModelListQueryCommand(new ManufacturerId(item.Id), Paggination.Create(CatalogPage, 1)));

            if (models.IsError)
            {
                continue;
            }

            foreach (GetDeviceModelListItem model in models.Value.Data)
            {
                modelNames[model.Id] = (item.Name, model.Name);
                manufacturerOfModel[model.Id] = item.Id;
            }
        }
    }

    private string NameOf(Guid model) => modelNames.TryGetValue(model, out (string Manufacturer, string Model) name)
        ? Localizer.Text(ConnectionSettingsUiTexts.ModelName, new { name.Manufacturer, name.Model })
        : model.ToString();

    private Task PickManufacturerAsync(Guid? picked)
    {
        manufacturer = picked;
        modelToAdd = null;
        return Task.CompletedTask;
    }

    private Task AddPickedAsync() => modelToAdd is { } model ? AddAsync(model) : Task.CompletedTask;

    // Public for the tests, which send an add and a remove as the picker and a chip's close do.
    public Task AddAsync(Guid model) => SendGuardedAsync(new AddModelDefaultCommand(Settings, new DeviceModelReference(model)));

    public Task RemoveAsync(Guid model) => SendGuardedAsync(new RemoveModelDefaultCommand(Settings, new DeviceModelReference(model)));

    private async Task SendGuardedAsync<TResponse>(IRequest<ErrorOr<TResponse>> command)
    {
        if (Context.Version is not { } expected)
        {
            return;
        }

        busy = true;
        ErrorOr<Versioned<TResponse>> result = await Dispatcher.SendVersionedAsync(command, expected);
        busy = false;

        if (result.IsError)
        {
            ErrorPresenter.Notify(result.Errors);
        }

        modelToAdd = null;
        await Context.ReloadAsync();
    }
}
