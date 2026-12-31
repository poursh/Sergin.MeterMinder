using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Delete;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Update;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.ConnectionProfiles;

/// <summary>
/// The connection profile's generated views: routes, titles and the labels the commands cannot imply.
/// </summary>
internal sealed class ConnectionProfileViewConfiguration : IAggregateViewConfiguration<ConnectionProfile>
{
    public void Configure(AggregateViewBuilder<ConnectionProfile> view)
    {
        view.Title(ConnectionProfileUiTexts.Title)
            .Routes(
                "/dc/connection-profiles",
                id => $"/dc/connection-profiles/{id}",
                "/dc/connection-profiles/new",
                id => $"/dc/connection-profiles/{id}/edit");

        view.Command<CreateConnectionProfileCommand>().Label(ConnectionProfileUiTexts.New);
        view.Command<DeleteConnectionProfileCommand>()
            .ConfirmDelete(ConnectionProfileUiTexts.DeleteTitle, ConnectionProfileUiTexts.DeleteConfirm)
            .ConfirmDeleteMany(ConnectionProfileUiTexts.DeleteManyTitle, ConnectionProfileUiTexts.DeleteManyConfirm);

        view.Detail<ConnectionProfileQueryResponse>(detail => detail.Title(x => x.Name));
        view.List<GetConnectionProfileListItem>(list => list.Title(x => x.Name).SearchPlaceholder(ConnectionProfileUiTexts.SearchPlaceholder));
        view.Form<CreateConnectionProfileCommand>(form => form.Title(ConnectionProfileUiTexts.New));
        view.Form<UpdateConnectionProfileCommand>(form => form.Title(ConnectionProfileUiTexts.EditTitle));
    }
}
