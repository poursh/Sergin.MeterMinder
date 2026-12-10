using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.ClearKey;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Presentation.Blazor.Actions;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Dialogs;
using Sergin.SharedKernel.Presentation.Blazor.Errors;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>
/// The keys section of the generated device profile detail (its entities slot): each key as Own, From model or Not set; Set
/// keys opens <see cref="SetKeysDialog"/> with the version the view holds; and each key the device holds itself has a Clear,
/// which asks first and sends <see cref="ClearDeviceKeyCommand"/> at that version, so the device inherits its model's default
/// again. The view reads the profile again after either. The actions are hidden from a user without
/// <c>permission.cn.devices.keys</c> (profiles are global, so on any scope).
/// </summary>
public sealed partial class DeviceProfileKeysSlot
{
    private bool busy;

    /// <summary>The detail view's context: the loaded profile, the version it was loaded at and a way to reload it.</summary>
    [Parameter]
    public AggregateViewContext Context { get; set; } = default!;

    [Inject]
    private IDialogService DialogService { get; set; } = default!;

    [Inject]
    private ISerginDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private IUiErrorPresenter ErrorPresenter { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private DeviceProfileQueryResponse? Record => Context.Record as DeviceProfileQueryResponse;

    private IReadOnlyList<SerginPageAction> Actions =>
    [
        new(
            DeviceProfileUiTexts.SetKeys,
            Icons.Material.Filled.Key,
            SerginActionKind.Secondary,
            OnClick: EventCallback.Factory.Create(this, OpenAsync),
            Permission: DeviceProfilePermissions.Keys,
            AnyScope: true,
            Disabled: Context.Version is null || busy),
        .. ClearAction(DeviceKeyKind.Encryption, DeviceProfileUiTexts.ClearEncryptionKey, Record?.EncryptionKeySource),
        .. ClearAction(DeviceKeyKind.Authentication, DeviceProfileUiTexts.ClearAuthenticationKey, Record?.AuthenticationKeySource),
        .. ClearAction(DeviceKeyKind.Master, DeviceProfileUiTexts.ClearMasterKey, Record?.MasterKeySource),
    ];

    private string SourceText(ValueSource source) => Localizer.Text(DeviceProfileTexts.ValueSourceValues.For(source));

    private IEnumerable<SerginPageAction> ClearAction(DeviceKeyKind key, TextDefinition label, ValueSource? source)
    {
        if (source == ValueSource.Own)
        {
            yield return new(
                label,
                Icons.Material.Outlined.KeyOff,
                SerginActionKind.Danger,
                OnClick: EventCallback.Factory.Create(this, () => ClearAsync(key)),
                Permission: DeviceProfilePermissions.Keys,
                AnyScope: true,
                Disabled: Context.Version is null || busy);
        }
    }

    private async Task OpenAsync()
    {
        if (Context.Version is not { } version)
        {
            return;
        }

        DialogParameters<SetKeysDialog> parameters = new()
        {
            { dialog => dialog.Id, Context.TargetIds[0] },
            { dialog => dialog.Version, version },
        };

        IDialogReference dialog = await DialogService.ShowAsync<SetKeysDialog>(
            Localizer.Text(DeviceProfileUiTexts.SetKeys),
            parameters,
            new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true });

        await dialog.Result;

        // Reload however the dialog closed: a cancelled one may have seen the record change, and the next open must
        // not send the version this one was opened with.
        await Context.ReloadAsync();
    }

    // Internal, not private: a test may drive Clear as the button does, past the confirmation.
    internal async Task ClearConfirmedAsync(DeviceKeyKind key)
    {
        if (Context.Version is not { } version)
        {
            return;
        }

        busy = true;

        try
        {
            ErrorOr<Versioned<ClearDeviceKeyCommandResponse>> result = await Dispatcher.SendVersionedAsync(
                new ClearDeviceKeyCommand(new DeviceProfileId(Context.TargetIds[0]), key), version);

            if (result.IsError)
            {
                ErrorPresenter.Notify(result.Errors);
            }
            else
            {
                Snackbar.Add(Localizer.Text(DeviceProfileUiTexts.KeyCleared), Severity.Success);
            }
        }
        finally
        {
            busy = false;
        }

        // Reload either way: a stale answer means the record moved on, and the next Clear must be sent at its new version.
        await Context.ReloadAsync();
    }

    private async Task ClearAsync(DeviceKeyKind key)
    {
        if (await DialogService.ConfirmDeleteAsync(
            Localizer,
            DeviceProfileUiTexts.ClearKeyConfirmTitle,
            DeviceProfileUiTexts.ClearKeyConfirm,
            confirmText: DeviceProfileUiTexts.Clear))
        {
            await ClearConfirmedAsync(key);
        }
    }
}
