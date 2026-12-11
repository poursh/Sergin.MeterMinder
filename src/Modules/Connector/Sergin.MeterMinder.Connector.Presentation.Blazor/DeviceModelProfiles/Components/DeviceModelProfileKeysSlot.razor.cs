using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceModelProfiles.Commands.ClearKey;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceModelProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Presentation.Blazor.Actions;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Dialogs;
using Sergin.SharedKernel.Presentation.Blazor.Errors;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceModelProfiles.Components;

/// <summary>
/// The default keys section of the generated device model profile detail (its entities slot): Set default keys opens
/// <see cref="SetDefaultKeysDialog"/> with the version the view holds, and each key that is set has a Clear, which asks first
/// and sends <see cref="ClearDefaultKeyCommand"/> at that version. The view reads the profile again after either. The actions
/// are hidden from a user without <c>permission.cn.device-model-profiles.keys</c> (the records are global, so on any scope).
/// </summary>
public sealed partial class DeviceModelProfileKeysSlot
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

    private DeviceModelProfileQueryResponse? Record => Context.Record as DeviceModelProfileQueryResponse;

    private IReadOnlyList<SerginPageAction> Actions =>
    [
        new(
            DeviceModelProfileUiTexts.SetKeys,
            Icons.Material.Filled.Key,
            SerginActionKind.Secondary,
            OnClick: EventCallback.Factory.Create(this, OpenAsync),
            Permission: DeviceModelProfilePermissions.Keys,
            AnyScope: true,
            Disabled: Context.Version is null || busy),
        .. ClearAction(DeviceKeyKind.Encryption, DeviceModelProfileUiTexts.ClearEncryptionKey, Record?.EncryptionKeySet),
        .. ClearAction(DeviceKeyKind.Authentication, DeviceModelProfileUiTexts.ClearAuthenticationKey, Record?.AuthenticationKeySet),
        .. ClearAction(DeviceKeyKind.Master, DeviceModelProfileUiTexts.ClearMasterKey, Record?.MasterKeySet),
    ];

    private IEnumerable<SerginPageAction> ClearAction(DeviceKeyKind key, TextDefinition label, bool? set)
    {
        if (set == true)
        {
            yield return new(
                label,
                Icons.Material.Outlined.KeyOff,
                SerginActionKind.Danger,
                OnClick: EventCallback.Factory.Create(this, () => ClearAsync(key)),
                Permission: DeviceModelProfilePermissions.Keys,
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

        DialogParameters<SetDefaultKeysDialog> parameters = new()
        {
            { dialog => dialog.Id, Context.TargetIds[0] },
            { dialog => dialog.Version, version },
        };

        IDialogReference dialog = await DialogService.ShowAsync<SetDefaultKeysDialog>(
            Localizer.Text(DeviceModelProfileUiTexts.SetKeys),
            parameters,
            new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true });

        await dialog.Result;

        // Reload however the dialog closed: a cancelled one may have seen the record change, and the next open must not send
        // the version this one was opened with.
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
            ErrorOr<Versioned<ClearDefaultKeyCommandResponse>> result = await Dispatcher.SendVersionedAsync(
                new ClearDefaultKeyCommand(new DeviceModelProfileId(Context.TargetIds[0]), key), version);

            if (result.IsError)
            {
                ErrorPresenter.Notify(result.Errors);
            }
            else
            {
                Snackbar.Add(Localizer.Text(DeviceModelProfileUiTexts.KeyCleared), Severity.Success);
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
            DeviceModelProfileUiTexts.ClearKeyConfirmTitle,
            DeviceModelProfileUiTexts.ClearKeyConfirm,
            confirmText: DeviceModelProfileUiTexts.Clear))
        {
            await ClearConfirmedAsync(key);
        }
    }
}
