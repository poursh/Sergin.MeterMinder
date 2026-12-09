using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.Delete;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.Update;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Presentation.Blazor.ConnectionProfiles.Components;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.ConnectionProfiles;

/// <summary>
/// The connection profile's generated views: routes, titles and the labels the commands cannot imply, and the model
/// defaults section on the detail page.
/// </summary>
internal sealed class ConnectionProfileViewConfiguration : IAggregateViewConfiguration<ConnectionProfile>
{
    public void Configure(AggregateViewBuilder<ConnectionProfile> view)
    {
        view.Title(ConnectionProfileUiTexts.Title)
            .Routes(
                "/cn/connection-profiles",
                id => $"/cn/connection-profiles/{id}",
                "/cn/connection-profiles/new",
                id => $"/cn/connection-profiles/{id}/edit");

        view.Command<CreateConnectionProfileCommand>().Label(ConnectionProfileUiTexts.New);
        view.Command<DeleteConnectionProfileCommand>()
            .ConfirmDelete(ConnectionProfileUiTexts.DeleteTitle, ConnectionProfileUiTexts.DeleteConfirm)
            .ConfirmDeleteMany(ConnectionProfileUiTexts.DeleteManyTitle, ConnectionProfileUiTexts.DeleteManyConfirm);

        view.Detail<ConnectionProfileQueryResponse>(detail =>
        {
            detail.Title(x => x.Name);
            detail.Field(x => x.DeviceModelIds).Hidden();
        });
        view.List<GetConnectionProfileListItem>(list => list.Title(x => x.Name).SearchPlaceholder(ConnectionProfileUiTexts.SearchPlaceholder));
        view.Form<CreateConnectionProfileCommand>(form => form.Title(ConnectionProfileUiTexts.New));
        view.Form<UpdateConnectionProfileCommand>(form => form.Title(ConnectionProfileUiTexts.EditTitle));

        // The model defaults, a value list: its add and remove commands have no generated place, so the slot draws them.
        view.Slot<ModelDefaultsSlot>(SerginViewSlot.DetailEntities);
    }
}
