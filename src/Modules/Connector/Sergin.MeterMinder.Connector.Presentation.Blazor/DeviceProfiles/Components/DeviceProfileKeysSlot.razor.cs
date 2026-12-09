using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.SharedKernel.Presentation.Blazor.Actions;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>
/// The keys section of the generated device profile detail (its entities slot): Set keys opens <see cref="SetKeysDialog"/>
/// with the version the view holds, and the view reads the profile again once the keys are saved. The action is hidden from
/// a user without <c>permission.cn.devices.keys</c> (profiles are global, so on any scope).
/// </summary>
public sealed partial class DeviceProfileKeysSlot
{
    /// <summary>The detail view's context: the loaded profile, the version it was loaded at and a way to reload it.</summary>
    [Parameter]
    public AggregateViewContext Context { get; set; } = default!;

    [Inject]
    private IDialogService DialogService { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private IReadOnlyList<SerginPageAction> Actions =>
    [
        new(
            DeviceProfileUiTexts.SetKeys,
            Icons.Material.Filled.Key,
            SerginActionKind.Secondary,
            OnClick: EventCallback.Factory.Create(this, OpenAsync),
            Permission: DeviceProfilePermissions.Keys,
            AnyScope: true,
            Disabled: Context.Version is null),
    ];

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
}
