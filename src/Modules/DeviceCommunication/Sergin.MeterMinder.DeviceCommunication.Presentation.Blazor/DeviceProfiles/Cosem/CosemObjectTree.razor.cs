using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Microsoft.AspNetCore.Components;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>The left panel of the COSEM page: the Discover and promote buttons and the "Any object…" link on top, then the objects (the meter's stored list, else the device standard's) in one collapsible section per interface class, with a filter by name or OBIS code.</summary>
public sealed partial class CosemObjectTree
{
    private readonly HashSet<ushort> expanded = [];
    private string? filter;
    private (ushort ClassId, string Obis)? shown;

    /// <summary>The objects the standard lists, in its order.</summary>
    [Parameter]
    [EditorRequired]
    public IReadOnlyList<CosemObjectDefinition> Objects { get; set; } = [];

    /// <summary>Where the objects come from (the meter's list and when it was read, or the standard's); nothing shows when null.</summary>
    [Parameter]
    public string? Caption { get; set; }

    /// <summary>The selected object: its class and its OBIS code, as the tree lists them.</summary>
    [Parameter]
    public (ushort ClassId, string Obis)? SelectedObject { get; set; }

    /// <summary>True when the person may send a free-form request: the "Any object…" link shows.</summary>
    [Parameter]
    public bool CanFreeForm { get; set; }

    /// <summary>True while a request is under way: "Any object…" is disabled.</summary>
    [Parameter]
    public bool Busy { get; set; }

    [Parameter]
    public EventCallback<CosemObjectDefinition> OnSelect { get; set; }

    [Parameter]
    public EventCallback OnAnyObject { get; set; }

    /// <summary>True when the device has a profile: the Discover button shows.</summary>
    [Parameter]
    public bool CanDiscover { get; set; }

    /// <summary>True while the Discover read runs: the button shows a spinner.</summary>
    [Parameter]
    public bool Discovering { get; set; }

    [Parameter]
    public EventCallback OnDiscover { get; set; }

    /// <summary>The label of the button that makes the meter's objects the firmware's list; null hides the button.</summary>
    [Parameter]
    public string? PromoteText { get; set; }

    /// <summary>Why that button is disabled, shown under it; null when it may be used.</summary>
    [Parameter]
    public string? PromoteReason { get; set; }

    /// <summary>True while the promotion runs: the button shows a spinner.</summary>
    [Parameter]
    public bool Promoting { get; set; }

    [Parameter]
    public EventCallback OnPromote { get; set; }

    /// <summary>The names of objects, classes, methods and commands.</summary>
    [Parameter]
    public CosemNames Names { get; set; } = CosemNames.BuiltIn;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private IEnumerable<CosemObjectGroup> Groups => Objects
        .Where(Matches)
        .GroupBy(item => item.ClassId)
        .Select(group => new CosemObjectGroup(group.Key, [.. group]));

    /// <inheritdoc />
    protected override void OnParametersSet()
    {
        // A newly selected object opens its class's section; the person's own opening and closing stays as it is.
        if (SelectedObject == shown)
        {
            return;
        }

        shown = SelectedObject;
        if (Objects.FirstOrDefault(IsSelected) is { } selected)
        {
            expanded.Add(selected.ClassId);
        }
    }

    // While the filter has text every matching class is open, so every match shows.
    private bool IsExpanded(ushort classId) => !string.IsNullOrWhiteSpace(filter) || expanded.Contains(classId);

    private void SetExpanded(ushort classId, bool open)
    {
        if (open)
        {
            expanded.Add(classId);
        }
        else
        {
            expanded.Remove(classId);
        }
    }

    private bool IsSelected(CosemObjectDefinition item) => SelectedObject == (item.ClassId, item.Obis);

    private string ClassText(ushort classId) => Names.ClassName(classId) is { } name
        ? Localizer.Text(name)
        : Localizer.Text(CosemUiTexts.UnknownClass, new { ClassId = classId });

    private string ObjectText(CosemObjectDefinition item) => Names.ObjectName(item) is { } name ? Localizer.Text(name) : item.Key;

    private bool Matches(CosemObjectDefinition item)
    {
        string? term = filter?.Trim();
        return string.IsNullOrEmpty(term)
            || ObjectText(item).Contains(term, StringComparison.OrdinalIgnoreCase)
            || item.Obis.Contains(term, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record CosemObjectGroup(ushort ClassId, IReadOnlyList<CosemObjectDefinition> Objects);
}
