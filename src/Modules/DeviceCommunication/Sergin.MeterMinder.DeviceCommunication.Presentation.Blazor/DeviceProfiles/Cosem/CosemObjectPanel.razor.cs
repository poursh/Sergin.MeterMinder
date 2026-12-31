using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// The right panel of the COSEM page: the selected object's name, OBIS code and class, a table of its attributes (latest
/// value, commands) and a table of its methods. The rows follow the person's rights and the standard's catalog; a Get also
/// needs the meter's read right when the object came from its stored object list.
/// </summary>
public sealed partial class CosemObjectPanel
{
    [Parameter]
    [EditorRequired]
    public CosemObjectDefinition CosemObject { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public CosemCatalog Catalog { get; set; } = default!;

    [Parameter]
    [EditorRequired]
    public CosemRights Rights { get; set; } = default!;

    /// <summary>The tree's source: the object's class (known, else numbered from the meter's list) and the meter's read rights.</summary>
    [Parameter]
    [EditorRequired]
    public CosemTreeSource Source { get; set; } = default!;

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
    public Func<CosemRowSend, Task<bool>> OnSend { get; set; } = _ => Task.FromResult(false);

    [Parameter]
    public EventCallback<CosemValueView> OnView { get; set; }

    /// <summary>Reads every attribute of the object; the button shows only when the page handles it.</summary>
    [Parameter]
    public EventCallback OnGetAll { get; set; }

    /// <summary>The device's own name, typed to confirm a strong command.</summary>
    [Parameter]
    public string? DeviceName { get; set; }

    /// <summary>The names of objects, classes, methods and commands.</summary>
    [Parameter]
    public CosemNames Names { get; set; } = CosemNames.BuiltIn;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private CosemInterfaceClass Class => Source.ClassFor(CosemObject);

    private string ObjectText => Names.ObjectName(CosemObject) is { } name ? Localizer.Text(name) : CosemObject.Key;

    private string ClassText => Names.ClassName(CosemObject.ClassId) is { } name
        ? Localizer.Text(name)
        : Localizer.Text(CosemUiTexts.UnknownClass, new { CosemObject.ClassId });

    private string ClassLine => Localizer.Text(CosemUiTexts.ClassVersion, new { Class = ClassText, CosemObject.Version });

    // A profile (class 7): its capture_objects (attribute 3) and capture_period (attribute 4), once read.
    private CosemProfileLayout? ProfileLayout => CosemObject.ClassId == 7
        ? CosemProfileLayout.Read(ValueOf(3)?.ResultXml, ValueOf(4)?.ResultXml)
        : null;

    private CosemAttributeValue? ValueOf(byte index) => Values.FirstOrDefault(value => value.Index == index);
}
