using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles;
using Sergin.SharedKernel.Presentation.Blazor.Errors;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;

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

    /// <summary>
    /// Reports what a dialog's Save was refused for and no field shows: every error that is not a validation error on one of
    /// <paramref name="fieldCodes"/>. A validation refusal on anything else (the profile gone, Device Management silent, the
    /// scope) never has its description rendered; the scope refusal has its declared text and the rest one generic text.
    /// </summary>
    public static void NotifySave(
        IUiErrorPresenter presenter,
        ISnackbar snackbar,
        IStringLocalizer localizer,
        IReadOnlyList<Error> errors,
        IReadOnlyCollection<string> fieldCodes)
    {
        List<Error> rest = [];
        bool refused = false;

        foreach (Error error in errors)
        {
            if (error.Type != ErrorType.Validation || error.Code == DeviceProfileErrorCodes.NotPermittedOnScope)
            {
                rest.Add(error);
            }
            else if (!fieldCodes.Contains(error.Code))
            {
                refused = true;
            }
        }

        Notify(presenter, snackbar, localizer, rest);

        if (refused)
        {
            snackbar.Add(localizer.Text(DeviceProfileUiTexts.ConnectionNotSaved), Severity.Warning);
        }
    }
}
