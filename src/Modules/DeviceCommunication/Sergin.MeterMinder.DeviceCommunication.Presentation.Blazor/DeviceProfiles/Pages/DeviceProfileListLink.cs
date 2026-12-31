using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetFirmwareOptions;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;
using Sergin.SharedKernel.Presentation.Blazor.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Pages;

/// <summary>
/// The link contract of the device profile list: <c>/dc/device-profiles?firmware={guid}</c>, with an optional
/// <c>&amp;differs=true</c>, and the filters it opens the list with. A <c>firmware</c> that is not a Guid, and any <c>differs</c>
/// other than <c>true</c>, are ignored. A Guid that names no live version is still sent, with the id as its chip's label, so the
/// list shows no rows.
/// </summary>
public static class DeviceProfileListLink
{
    /// <summary>The path a link to the list starts with.</summary>
    public const string Path = "/dc/device-profiles";

    /// <summary>The link to the profiles expecting <paramref name="firmwareVersionId"/>, only those that differ when asked.</summary>
    public static string To(Guid firmwareVersionId, bool differsOnly = false) =>
        $"{Path}?firmware={firmwareVersionId}{(differsOnly ? "&differs=true" : string.Empty)}";

    /// <summary>The filters <paramref name="firmware"/> and <paramref name="differs"/> (the query's texts) open the list with.</summary>
    public static async Task<IReadOnlyList<InitialListFilter>> FiltersAsync(
        ISerginDispatcher dispatcher, IStringLocalizer localizer, string? firmware, string? differs)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(localizer);

        List<InitialListFilter> filters = [];

        if (Guid.TryParse(firmware, out Guid id))
        {
            filters.Add(new InitialListFilter(DeviceProfileListFields.ExpectedFirmwareId, id.ToString(), await FirmwareLabelAsync(dispatcher, id)));
        }

        if (string.Equals(differs, bool.TrueString, StringComparison.OrdinalIgnoreCase))
        {
            filters.Add(new InitialListFilter(
                DeviceProfileListFields.ObjectListDiffers, DeviceObjectListDiffersFilter.DifferValue, localizer.Text(ShellTexts.Values.Yes)));
        }

        return filters;
    }

    // The version's own text; the id when no live version has it (or the options cannot be read), so the filter still shows.
    private static async Task<string> FirmwareLabelAsync(ISerginDispatcher dispatcher, Guid firmware)
    {
        ErrorOr<IReadOnlyList<FirmwareVersionOption>> options = await dispatcher.SendAsync(new GetFirmwareVersionOptionsQueryCommand());

        return !options.IsError && options.Value.FirstOrDefault(option => option.Id == firmware) is { } found
            ? DeviceExpectedFirmwareFilter.TextOf(found)
            : firmware.ToString();
    }
}
