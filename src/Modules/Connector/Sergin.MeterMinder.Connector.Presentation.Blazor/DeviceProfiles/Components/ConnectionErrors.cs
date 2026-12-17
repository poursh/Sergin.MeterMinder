using MudBlazor;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles;
using Sergin.SharedKernel.Presentation.Blazor.Errors;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>
/// How the Connection panel and its dialogs report a refused write. An error's own description is plain English, so the
/// profile commands' not-permitted-on-scope refusal is shown by its declared text; any other error goes through the presenter.
/// </summary>
internal static class ConnectionErrors
{
    public static void Notify(IUiErrorPresenter presenter, ISnackbar snackbar, IStringLocalizer localizer, IReadOnlyList<Error> errors)
    {
        foreach (Error error in errors)
        {
            if (error.Code == DeviceProfileErrorCodes.NotPermittedOnScope)
            {
                snackbar.Add(localizer.Text(DeviceProfileTexts.ProfileNotPermittedOnScope.Detail), Severity.Warning);
            }
            else
            {
                presenter.Notify(error);
            }
        }
    }
}
