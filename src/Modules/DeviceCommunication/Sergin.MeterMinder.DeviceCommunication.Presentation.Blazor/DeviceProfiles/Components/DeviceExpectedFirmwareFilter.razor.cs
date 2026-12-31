using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetFirmwareOptions;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;
using Sergin.SharedKernel.Presentation.Blazor.Errors;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>
/// The filter component of the device profile list's <c>expectedFirmwareId</c> field: an autocomplete over the live firmware
/// versions, each shown as "{model} · {version}". Firmware versions have no list query a picker could be generated from, so the
/// options come from <see cref="GetFirmwareVersionOptionsQueryCommand"/>. It names the chosen version for the filter's chip.
/// </summary>
public sealed partial class DeviceExpectedFirmwareFilter : IListFilterLabel
{
    private IReadOnlyList<FirmwareVersionOption> options = [];

    [Parameter]
    public Guid? Value { get; set; }

    [Parameter]
    public EventCallback<Guid?> ValueChanged { get; set; }

    [Inject]
    private ISerginDispatcher Dispatcher { get; set; } = default!;

    [Inject]
    private IUiErrorPresenter ErrorPresenter { get; set; } = default!;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private FirmwareVersionOption? Selected => options.FirstOrDefault(option => option.Id == Value);

    /// <summary>The text an option shows: "{model} · {version}", or only the version while the copy lacks the model.</summary>
    public static string TextOf(FirmwareVersionOption? option)
    {
        if (option is null)
        {
            return string.Empty;
        }

        return option.ModelName is { } model ? $"{model} · {option.Version}" : option.Version;
    }

    public string? LabelOf(Guid value) => options.FirstOrDefault(option => option.Id == value) is { } found ? TextOf(found) : null;

    protected override async Task OnInitializedAsync()
    {
        ErrorOr<IReadOnlyList<FirmwareVersionOption>> result = await Dispatcher.SendAsync(new GetFirmwareVersionOptionsQueryCommand());

        if (result.IsError)
        {
            ErrorPresenter.Notify(result.FirstError);
            return;
        }

        options = result.Value;
    }

    private Task<IEnumerable<FirmwareVersionOption>> SearchAsync(string? text, CancellationToken cancellationToken) =>
        Task.FromResult(options.Where(option => string.IsNullOrWhiteSpace(text) || TextOf(option).Contains(text, StringComparison.OrdinalIgnoreCase)));

    private Task OnSelectedAsync(FirmwareVersionOption? option) => ValueChanged.InvokeAsync(option?.Id);
}
