using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.Create;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.Delete;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetOne;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.Update;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.MeterMinder.Connector.Presentation.Blazor.ConnectionSettingsAggregate.Components;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.ConnectionSettingsAggregate;

/// <summary>
/// The connection settings' generated views: routes, titles and the labels the commands cannot imply, and the model
/// defaults section on the detail page.
/// </summary>
internal sealed class ConnectionSettingsViewConfiguration : IAggregateViewConfiguration<ConnectionSettings>
{
    public void Configure(AggregateViewBuilder<ConnectionSettings> view)
    {
        view.Title(ConnectionSettingsUiTexts.Title)
            .Routes(
                "/cn/connection-settings",
                id => $"/cn/connection-settings/{id}",
                "/cn/connection-settings/new",
                id => $"/cn/connection-settings/{id}/edit");

        view.Command<CreateConnectionSettingsCommand>().Label(ConnectionSettingsUiTexts.New);
        view.Command<DeleteConnectionSettingsCommand>()
            .ConfirmDelete(ConnectionSettingsUiTexts.DeleteTitle, ConnectionSettingsUiTexts.DeleteConfirm)
            .ConfirmDeleteMany(ConnectionSettingsUiTexts.DeleteManyTitle, ConnectionSettingsUiTexts.DeleteManyConfirm);

        view.Detail<ConnectionSettingsQueryResponse>(detail =>
        {
            detail.Title(x => x.Name);
            detail.Field(x => x.DeviceModelIds).Hidden();
        });
        view.List<GetConnectionSettingsListItem>(list => list.Title(x => x.Name).SearchPlaceholder(ConnectionSettingsUiTexts.SearchPlaceholder));
        view.Form<CreateConnectionSettingsCommand>(form => form.Title(ConnectionSettingsUiTexts.New));
        view.Form<UpdateConnectionSettingsCommand>(form => form.Title(ConnectionSettingsUiTexts.EditTitle));

        // The model defaults, a value list: its add and remove commands have no generated place, so the slot draws them.
        view.Slot<ModelDefaultsSlot>(SerginViewSlot.DetailEntities);
    }
}
