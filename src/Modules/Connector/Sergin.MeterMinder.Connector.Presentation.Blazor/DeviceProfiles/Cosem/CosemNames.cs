using Sergin.MeterMinder.Connector.Application.Contracts.DeviceStandards;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Classes;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// The texts of the COSEM objects, commands, methods and classes a page shows: the ones the device standard names by key, else
/// the page's own (<see cref="CosemUiTexts"/>); null where neither has one.
/// </summary>
/// <param name="texts">The declared texts.</param>
/// <param name="standard">The device's standard.</param>
public sealed class CosemNames(TextCatalog? texts, IDeviceStandard? standard)
{
    /// <summary>The page's own texts alone, for a page that knows no standard.</summary>
    public static CosemNames BuiltIn { get; } = new(null, null);

    public TextDefinition? ObjectName(CosemObjectDefinition obj)
    {
        ArgumentNullException.ThrowIfNull(obj);

        return Named(obj.NameKey) ?? CosemUiTexts.ObjectName(obj.Key);
    }

    public TextDefinition? ClassName(ushort classId) =>
        Named(standard?.ClassNameKeys.GetValueOrDefault(classId)) ?? CosemUiTexts.ClassName(classId);

    /// <summary>What the method of the object does.</summary>
    public TextDefinition? MethodHelp(CosemObjectDefinition obj, CosemMethodDefinition method)
    {
        ArgumentNullException.ThrowIfNull(obj);
        ArgumentNullException.ThrowIfNull(method);

        return Named(method.HelpKey) ?? CosemUiTexts.MethodHelp(obj.ClassId, method.Index);
    }

    /// <summary>The label of the catalog entry <paramref name="key"/>.</summary>
    public TextDefinition? EntryLabel(string key) => Named(standard?.Catalog.Find(key)?.LabelKey) ?? CosemUiTexts.EntryLabel(key);

    /// <summary>What the person confirms before the entry <paramref name="key"/> is sent.</summary>
    public TextDefinition? EntryConfirm(string key) => Named(standard?.Catalog.Find(key)?.ConfirmKey) ?? CosemUiTexts.EntryConfirm(key);

    private TextDefinition? Named(string? key) => texts?.CosemTextOf(key);
}
