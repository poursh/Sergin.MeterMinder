using System.Globalization;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetGatewayAddress;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Errors;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>
/// Sets a meter's address on its gateway's network. Save sends <see cref="SetGatewayAddressCommand"/> at the version the panel
/// read; a refusal shows under its field or as a notification and keeps the dialog open with what was typed, a stale version
/// after reading it again. A meter that is no longer under the gateway the dialog names closes it: the address was typed for that
/// gateway, and under another it could reach a different meter. So does a gateway that now takes the address in the other form, hex
/// or a meter number: the same digits may be both. The dialog cannot be dismissed while it sends; when a navigation
/// closes it then, the refusal is notified.
/// </summary>
public sealed partial class SetGatewayAddressDialog : IDisposable
{
    private static readonly string[] FieldCodes =
    [
        nameof(SetGatewayAddressCommand.NetworkId),
        nameof(SetGatewayAddressCommand.PhysicalAddressHex),
    ];

    private IReadOnlyList<Error> errors = [];
    private RowVersion version = default!;
    private bool busy;
    private bool changed;
    private bool gone;
    private bool focusRefused;
    private MudTextField<string>? networkField;
    private MudTextField<string>? addressField;

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public GatewayMeterAddress Meter { get; set; } = default!;

    [Inject]
    private ISerginDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private IUiErrorPresenter ErrorPresenter { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    /// <summary>The network id as typed: text, so that a refused one stays as it was.</summary>
    internal string? NetworkId { get; set; }

    /// <summary>The physical address as typed: hex, or the meter number when the gateway knows its meters by number.</summary>
    internal string? PhysicalAddress { get; set; }

    // Beside a meter number only: the bytes of what is typed, or of the stored address while nothing is.
    private string? BytesSent => (Meter.AddressIsText, string.IsNullOrWhiteSpace(PhysicalAddress)) switch
    {
        (false, _) => null,
        (true, true) => Meter.PhysicalAddress,
        _ => MeterNumberText.ToHex(PhysicalAddress),
    };

    private string Intro => Meter.GatewayDeviceIdText is { } gateway
        ? Localizer.Text(DeviceProfileUiTexts.AddressIntro, new { Gateway = gateway })
        : Localizer.Text(DeviceProfileUiTexts.AddressIntroHidden);

    public void Dispose() => gone = true;

    protected override void OnInitialized()
    {
        version = Meter.Version;
        NetworkId = (Meter.NetworkId ?? 0).ToString(CultureInfo.InvariantCulture);
        PhysicalAddress = Meter.AddressIsText ? MeterNumberText.FromHex(Meter.PhysicalAddress) : Meter.PhysicalAddress;
    }

    // Disabling Save while it sends drops the keyboard to the page, where Escape no longer reaches the dialog. The render after a
    // refusal has the fields and the buttons enabled again, so the refused field, or the first, takes the keyboard back.
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!focusRefused || busy)
        {
            return;
        }

        focusRefused = false;
        bool atAddress = ErrorOf(nameof(SetGatewayAddressCommand.NetworkId)) is null
            && ErrorOf(nameof(SetGatewayAddressCommand.PhysicalAddressHex)) is not null;

        if ((atAddress ? addressField : networkField) is { } field)
        {
            await field.FocusAsync();
        }
    }

    private string? ErrorOf(string property) =>
        errors.FirstOrDefault(error => error.Type == ErrorType.Validation && error.Code == property) is { Description: { Length: > 0 } text }
            ? text
            : null;

    // Internal, not private: a test may drive Save as the button does.
    internal async Task SaveAsync()
    {
        if (busy)
        {
            return;
        }

        if (!byte.TryParse(NetworkId?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out byte network))
        {
            errors = [Error.Validation(nameof(SetGatewayAddressCommand.NetworkId), Localizer.Text(DeviceProfileUiTexts.NetworkIdRange))];
            focusRefused = true;
            return;
        }

        if ((Meter.AddressIsText ? MeterNumberText.ToHex(PhysicalAddress) : PhysicalAddress ?? string.Empty) is not { } hex)
        {
            errors = [Error.Validation(nameof(SetGatewayAddressCommand.PhysicalAddressHex), Localizer.Text(DeviceProfileUiTexts.MeterNumberFormat))];
            focusRefused = true;
            return;
        }

        busy = true;

        try
        {
            await MudDialog.HoldOpenAsync();

            ErrorOr<Versioned<SetGatewayAddressCommandResponse>> result = await Dispatcher.SendVersionedAsync(
                new SetGatewayAddressCommand(new DeviceProfileId(Meter.ProfileId), network, hex), version);

            if (result.IsError)
            {
                await RefusedAsync(result.Errors);
                return;
            }

            Snackbar.Add(Localizer.Text(DeviceProfileUiTexts.AddressSaved), Severity.Success);
            MudDialog.Close(DialogResult.Ok(true));
        }
        finally
        {
            busy = false;
        }
    }

    private async Task RefusedAsync(List<Error> refusal)
    {
        if (gone)
        {
            ConnectionErrors.Notify(ErrorPresenter, Snackbar, Localizer, refusal);
            return;
        }

        errors = refusal;

        // No field explains it, so the profile may have moved on.
        if (refusal.Exists(error => error.Type != ErrorType.Validation || !FieldCodes.Contains(error.Code))
            && await ReadAgainAsync() is { } current)
        {
            if (current.Value.GatewayDeviceId != Meter.GatewayDeviceId || current.Value.GatewaySignsIn != Meter.AddressIsText)
            {
                Snackbar.Add(Localizer.Text(DeviceProfileUiTexts.GatewayChanged), Severity.Warning);
                MudDialog.Cancel();
                return;
            }

            changed = version != current.Version;
            version = current.Version;
        }

        ConnectionErrors.NotifySave(ErrorPresenter, Snackbar, Localizer, refusal, FieldCodes);
        await MudDialog.LetCloseAsync();
        focusRefused = true;
    }

    private async Task<Versioned<DeviceProfileQueryResponse>?> ReadAgainAsync()
    {
        ErrorOr<Versioned<DeviceProfileQueryResponse>> current =
            await Dispatcher.SendVersionedAsync(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(Meter.ProfileId)));

        return current.IsError ? null : current.Value;
    }

    private void Cancel() => MudDialog.Cancel();
}
