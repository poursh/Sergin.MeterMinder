using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Classes;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// The right panel of the COSEM page: the selected object's name, OBIS code and class, a table of its attributes (latest
/// value, commands) and a table of its methods. The rows follow the person's rights and the standard's catalog.
/// </summary>
public sealed partial class CosemObjectPanel
{
    [Parameter]
    [EditorRequired]
#pragma warning disable CA1720 // the COSEM object, named as the components' contract names it
    public CosemObjectDefinition Object { get; set; } = default!;
#pragma warning restore CA1720

    [Parameter]
    [EditorRequired]
    public CosemCatalog Catalog { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public CosemRights Rights { get; set; } = default!;

    /// <summary>The latest successful Get of each attribute of the object that has been read.</summary>
    [Parameter]
    public IReadOnlyList<CosemAttributeValue> Values { get; set; } = [];

    /// <summary>The key of the command whose request is being sent, or null.</summary>
    [Parameter]
    public string? SendingKey { get; set; }

    /// <summary>True while a request is under way: every command but the sending one is disabled.</summary>
    [Parameter]
    public bool Busy { get; set; }

    [Parameter]
    public TimeZoneInfo TimeZone { get; set; } = TimeZoneInfo.Utc;

    [Parameter]
    public EventCallback<CosemRowSend> OnSend { get; set; }

    [Parameter]
    public EventCallback<CosemValueView> OnView { get; set; }

    /// <summary>Reads every attribute of the object; the button shows only when the page handles it.</summary>
    [Parameter]
    public EventCallback OnGetAll { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private CosemInterfaceClass? Class => CosemInterfaceClasses.Find(Object.ClassId);

    private string ObjectText => CosemUiTexts.ObjectName(Object.Key) is { } name ? Localizer.Text(name) : Object.Key;

    private string ClassText => CosemUiTexts.ClassName(Object.ClassId) is { } name
        ? Localizer.Text(name)
        : Localizer.Text(CosemUiTexts.UnknownClass, new { Object.ClassId });

    private string ClassLine => Localizer.Text(CosemUiTexts.ClassVersion, new { Class = ClassText, Object.Version });

    private CosemAttributeValue? ValueOf(byte index) => Values.FirstOrDefault(value => value.Index == index);
}
