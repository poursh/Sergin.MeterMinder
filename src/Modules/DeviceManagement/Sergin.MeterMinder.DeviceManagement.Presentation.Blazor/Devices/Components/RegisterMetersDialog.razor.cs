using Microsoft.AspNetCore.Components;
using MudBlazor;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.RegisterUnderGateway;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Presentation.Blazor.Errors;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices.Components;

/// <summary>
/// Registers meters under a gateway. Opened from a gateway it offers the meters that are under no gateway, one or more to
/// pick; opened from a meter it offers the gateways, one to pick. The devices are searched on the server. Register sends one
/// <see cref="RegisterDeviceUnderGatewayCommand"/> per meter, at the version read just before it, so one refusal does not stop
/// the others; with any refusal the dialog stays open and lists the refused meters with their reasons. It cannot be dismissed
/// while it sends; when a navigation closes it then, the refusals are notified instead.
/// </summary>
public sealed partial class RegisterMetersDialog : IDisposable
{
    /// <summary>The most devices one search shows; the search narrows down the rest.</summary>
    internal const int MaxShown = 20;

    private static readonly Filtering gateways = Filtering.Create(
        $$"""[{"id":"{{DeviceListFields.Kind}}","value":"{{DeviceKindNames.Gateway}}","mode":"equals"}]""");

    private static readonly Filtering freeMeters = Filtering.Create(
        $$"""
        [{"id":"{{DeviceListFields.Kind}}","value":"{{DeviceKindNames.Meter}}","mode":"equals"},
         {"id":"{{DeviceListFields.UnderGateway}}","value":"false","mode":"equals"}]
        """);

    private static readonly Sorting byDeviceId = Sorting.Create($$"""[{"id":"{{DeviceListFields.DeviceId}}","desc":false}]""");

    // Kept in the order picked, and across searches.
    private readonly List<GetDeviceListItem> picked = [];
    private string? term;
    private int total;
    private int searches;
    private bool busy;
    private bool sent;
    private bool gone;
    private bool focusSearch;
    private MudTextField<string>? searchField;

    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = default!;

    /// <summary>The device whose page opened the dialog: the gateway to register under, or the meter to register.</summary>
    [Parameter]
    [EditorRequired]
    public DeviceQueryResponse Device { get; set; } = default!;

    [Inject]
    private ISerginDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private IUiErrorPresenter ErrorPresenter { get; set; } = default!;

    [Inject]
    private ISnackbar Snackbar { get; set; } = default!;

    [Inject]
    private ICultureFormatter Formatter { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    // Internal, not private: the tests read what the dialog offers and what it says was refused.
    internal bool Loaded { get; private set; }

    internal IReadOnlyList<GetDeviceListItem> Candidates { get; private set; } = [];

    internal IReadOnlyList<Refusal> Refusals { get; private set; } = [];

    private bool PicksGateway => Device.Kind == DeviceKind.Meter;

    private Guid? PickedGateway => picked.Count == 0 ? null : picked[0].Id;

    // A picked device that the search no longer finds stays in view, so nothing is registered unseen.
    private IReadOnlyList<GetDeviceListItem> Rows =>
        [.. picked.Where(pick => Candidates.All(candidate => candidate.Id != pick.Id)), .. Candidates];

    private string ListLabel => Localizer.Text(PicksGateway ? DeviceUiTexts.Gateways : DeviceUiTexts.FreeMeters);

    private string MoreText => Localizer.Text(
        DeviceUiTexts.MoreToRegister, new { Shown = Formatter.Number(Candidates.Count), Total = Formatter.Number(total) });

    private string RegisterText => PicksGateway || picked.Count == 0
        ? Localizer.Text(DeviceUiTexts.Register)
        : Localizer.Text(DeviceUiTexts.RegisterCount, new { Count = Formatter.Number(picked.Count) });

    private bool IsPicked(GetDeviceListItem device) => picked.Exists(pick => pick.Id == device.Id);

    public void Dispose() => gone = true;

    protected override Task OnInitializedAsync() => LoadAsync();

    // Disabling Register while it sends drops the keyboard to the page, where Escape no longer reaches the dialog. The render after
    // a refusal has the inputs enabled again, so the first of them takes the keyboard back.
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!focusSearch || busy)
        {
            return;
        }

        focusSearch = false;

        if (searchField is not null)
        {
            await searchField.FocusAsync();
        }
    }

    internal async Task SearchAsync(string? value)
    {
        term = value;
        await LoadAsync();
    }

    internal void Toggle(GetDeviceListItem device)
    {
        if (picked.RemoveAll(pick => pick.Id == device.Id) == 0)
        {
            picked.Add(device);
        }
    }

    internal void PickGateway(Guid? id)
    {
        GetDeviceListItem? gateway = Rows.FirstOrDefault(row => row.Id == id);
        picked.Clear();

        if (gateway is not null)
        {
            picked.Add(gateway);
        }
    }

    internal async Task RegisterAsync()
    {
        if (busy || picked.Count == 0)
        {
            return;
        }

        busy = true;

        try
        {
            await MudDialog.HoldOpenAsync();

            List<Refusal> refused = [];
            int registered = 0;

            foreach (GetDeviceListItem pick in picked.ToArray())
            {
                (Guid meterId, string meterDeviceId, Guid gatewayId) =
                    PicksGateway ? (Device.Id, Device.DeviceId, pick.Id) : (pick.Id, pick.DeviceId, Device.Id);
                ErrorOr<Success> result = await RegisterAsync(new DeviceIntenralId(meterId), new DeviceIntenralId(gatewayId));

                if (result.IsError)
                {
                    refused.Add(new Refusal(meterDeviceId, ReasonOf(result.Errors)));
                }
                else
                {
                    registered++;
                }
            }

            if (registered > 0)
            {
                sent = true;
                Snackbar.Add(Localizer.Text(DeviceUiTexts.Registered, new { Count = Formatter.Number(registered) }), Severity.Success);
            }

            if (refused.Count == 0)
            {
                MudDialog.Close(DialogResult.Ok(true));
                return;
            }

            if (!gone)
            {
                // The picks start over: a refused meter that is still free is offered again by the new read.
                Refusals = refused;
                picked.Clear();
                await LoadAsync();
            }

            // Asked after the read too: a navigation during it closed the dialog as well.
            if (gone)
            {
                foreach (Refusal refusal in refused)
                {
                    Snackbar.Add(Localizer.Text(DeviceUiTexts.MeterNotRegistered, new { refusal.DeviceId, refusal.Reason }), Severity.Error);
                }

                return;
            }

            await MudDialog.LetCloseAsync();
            focusSearch = true;
        }
        finally
        {
            busy = false;
        }
    }

    // List items carry no version, so each meter's is read just before its command.
    private async Task<ErrorOr<Success>> RegisterAsync(DeviceIntenralId meterId, DeviceIntenralId gatewayId)
    {
        ErrorOr<Versioned<DeviceQueryResponse>> meter = await Dispatcher.SendVersionedAsync(new GetDeviceByIdQueryCommand(meterId));

        if (meter.IsError)
        {
            return meter.Errors;
        }

        ErrorOr<Versioned<RegisterDeviceUnderGatewayCommandResponse>> result = await Dispatcher.SendVersionedAsync(
            new RegisterDeviceUnderGatewayCommand(meterId, gatewayId), meter.Value.Version);

        return result.IsError ? result.Errors : Result.Success;
    }

    private string ReasonOf(List<Error> errors) =>
        string.Join(' ', errors.Select(error => ErrorPresenter.Present(error).Detail).Distinct(StringComparer.Ordinal));

    // A slow answer to an earlier search never replaces the answer to a later one.
    private async Task LoadAsync()
    {
        int search = ++searches;

        ErrorOr<ListQueryResponse<GetDeviceListItem>> list = await Dispatcher.SendAsync(new GetDeviceListQueryCommand(
            Paggination.Create(MaxShown, 1),
            string.IsNullOrWhiteSpace(term) ? null : new Term(term),
            PicksGateway ? gateways : freeMeters,
            byDeviceId));

        if (search != searches)
        {
            return;
        }

        if (list.IsError)
        {
            ErrorPresenter.Notify(list.FirstError);
            return;
        }

        Candidates = [.. list.Value.Data];
        total = list.Value.Total;
        Loaded = true;
    }

    private void Cancel() => MudDialog.Cancel();

    /// <summary>A meter that was not registered, by its device id, and why.</summary>
    internal sealed record Refusal(string DeviceId, string Reason);
}
