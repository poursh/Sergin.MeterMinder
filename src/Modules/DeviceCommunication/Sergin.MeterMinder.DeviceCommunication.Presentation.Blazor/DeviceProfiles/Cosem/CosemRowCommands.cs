using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>What the operator may do on a request: read, write a curated request, or write anything.</summary>
public sealed record CosemRights(bool Read, bool Write, bool FreeForm);

/// <summary>How a row command is sent.</summary>
public enum CosemSendKind
{
    /// <summary>The open read of the attribute.</summary>
    Read,

    /// <summary>A curated catalog request.</summary>
    Write,

    /// <summary>A free-form request.</summary>
    FreeForm,

    /// <summary>The Discover task: reads the association's object_list, which the Connector stores as the meter's objects.</summary>
    Discover,

    /// <summary>A read of the profile buffer's rows captured between two date-times.</summary>
    ReadByDate,

    /// <summary>A read of the profile buffer's newest rows: entries_in_use first, then the entries that end at it.</summary>
    ReadLastRows,

    /// <summary>A read of one meter's rows between two times, from what a gateway stores for its meters.</summary>
    ReadByMeter,
}

/// <summary>One button on an attribute or method row.</summary>
/// <param name="Key">Identifies the button on its page: <c>{obis}:a{index}:{get|set|scaled|discover|by-date|last-rows|by-meter|x-entry}</c> or <c>{obis}:m{index}:run</c>.</param>
/// <param name="Operation">Get, Set or Action.</param>
/// <param name="Index">The attribute or method index.</param>
/// <param name="Sends">How it is sent.</param>
/// <param name="CatalogEntry">The curated entry's key, or null for an open read and a free-form request.</param>
/// <param name="ValueKind">Where the value to send comes from.</param>
/// <param name="Confirm">True when the operator must confirm first.</param>
/// <param name="Extra">True for a secondary button.</param>
/// <param name="Label">The button's text.</param>
/// <param name="Shape">What the entered value is made of, for a <see cref="CosemValueKind.Shaped"/> value.</param>
/// <param name="Strong">True when the operator must type the device's name to confirm.</param>
public sealed record CosemRowCommand(
    string Key,
    CosemOperation Operation,
    byte Index,
    CosemSendKind Sends,
    string? CatalogEntry,
    CosemValueKind ValueKind,
    bool Confirm,
    bool Extra,
    TextDefinition Label,
    CosemShape? Shape = null,
    bool Strong = false);

/// <summary>The buttons an attribute or method row offers, from the operator's rights and the device standard's catalog.</summary>
internal static class CosemRowCommands
{
    private const ushort RegisterClass = 3;

    /// <summary>The key of the "Get scaled" button of the object's value attribute.</summary>
    public static string ScaledKey(string obis) => $"{obis}:a2:scaled";

    /// <summary>The key a "Get all" run goes by.</summary>
    public static string AllKey(string obis) => $"{obis}:all";

    /// <summary>
    /// The attribute row's buttons. <paramref name="meterAllowsRead"/> false (the meter's association grants no read) removes
    /// Get, "Get scaled", "By date" and "Last rows", and so the attribute from "Get all"; <paramref name="meterReadsByEntry"/>
    /// false (the meter's list names selectors without by-entry) removes "Last rows" alone. Writes follow the catalog and the
    /// rights alone. An attribute that needs selective access has "By date" and "Last rows" in place of Get; one read by meter has "By meter and date" and nothing else. A secret, and
    /// what needs the typed name, is written by its own command only, never free-form.
    /// </summary>
    public static IReadOnlyList<CosemRowCommand> ForAttribute(
        CosemObjectDefinition obj, CosemAttributeDefinition attribute, CosemCatalog catalog, CosemRights rights, bool meterAllowsRead = true,
        bool meterReadsByEntry = true)
    {
        ArgumentNullException.ThrowIfNull(obj);
        ArgumentNullException.ThrowIfNull(attribute);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(rights);

        byte index = attribute.Index;
        string prefix = $"{obj.Obis}:a{index}";
        var commands = new List<CosemRowCommand>();

        if (attribute.ByMeter)
        {
            return rights.Read && meterAllowsRead
                ? [new($"{prefix}:by-meter", CosemOperation.Get, index, CosemSendKind.ReadByMeter, null, CosemValueKind.None, false, false, CosemUiTexts.ByMeter)]
                : [];
        }

        if (rights.Read && meterAllowsRead && !attribute.NeedsSelectiveAccess)
        {
            commands.Add(new($"{prefix}:get", CosemOperation.Get, index, CosemSendKind.Read, null, CosemValueKind.None, false, false, CosemUiTexts.Get));
        }

        // A buffer is never read whole: by a date range, or as its newest rows.
        if (rights.Read && meterAllowsRead && attribute.NeedsSelectiveAccess)
        {
            commands.Add(new($"{prefix}:by-date", CosemOperation.Get, index, CosemSendKind.ReadByDate, null, CosemValueKind.None, false, false, CosemUiTexts.ByDate));
            if (meterReadsByEntry)
            {
                commands.Add(new($"{prefix}:last-rows", CosemOperation.Get, index, CosemSendKind.ReadLastRows, null, CosemValueKind.None, false, false, CosemUiTexts.LastRows));
            }
        }

        if (index != 1)
        {
            CosemCatalogEntry? curated = Entries(catalog, obj, CosemOperation.Set, index)
                .FirstOrDefault(e => e.ValueKind != CosemValueKind.HesTimeNow);

            if (rights.Write && curated is not null)
            {
                commands.Add(new($"{prefix}:set", CosemOperation.Set, index, CosemSendKind.Write, curated.Key, curated.ValueKind, curated.Confirm, false, CosemUiTexts.Set, curated.Shape, curated.Strong));
            }
            else if (rights.FreeForm && curated is not { Strong: true } && (attribute.Shape is not { } shape || !CosemShapeSecrets.Has(shape)))
            {
                CosemValueKind kind = CosemTypedValue.IsSupported(attribute.DataType) ? CosemValueKind.TypedValue : CosemValueKind.None;
                commands.Add(new($"{prefix}:set", CosemOperation.Set, index, CosemSendKind.FreeForm, null, kind, true, false, CosemUiTexts.Set));
            }
        }

        if (rights.Write)
        {
            foreach (CosemCatalogEntry now in Entries(catalog, obj, CosemOperation.Set, index).Where(e => e.ValueKind == CosemValueKind.HesTimeNow))
            {
                commands.Add(new($"{prefix}:x-{now.Key}", CosemOperation.Set, index, CosemSendKind.Write, now.Key, now.ValueKind, now.Confirm, true, CosemUiTexts.SyncToHes));
            }
        }

        if (rights.Read && meterAllowsRead && obj.ClassId == RegisterClass && index == 2)
        {
            commands.Add(new(ScaledKey(obj.Obis), CosemOperation.Get, index, CosemSendKind.Read, null, CosemValueKind.None, false, true, CosemUiTexts.GetScaled));
        }

        // The association's object_list: read it as Discover does, so the tree follows it.
        if (rights.Read && obj.ClassId == AssociationObjectList.ClassId && index == AssociationObjectList.Index && string.Equals(obj.Obis, AssociationObjectList.Obis, StringComparison.Ordinal))
        {
            commands.Add(new($"{prefix}:discover", CosemOperation.Get, AssociationObjectList.Index, CosemSendKind.Discover, null, CosemValueKind.None, false, true, CosemUiTexts.RefreshTree));
        }

        return commands;
    }

    public static IReadOnlyList<CosemRowCommand> ForMethod(
        CosemObjectDefinition obj, CosemMethodDefinition method, CosemCatalog catalog, CosemRights rights)
    {
        ArgumentNullException.ThrowIfNull(obj);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(rights);

        string key = $"{obj.Obis}:m{method.Index}:run";
        CosemCatalogEntry? curated = Entries(catalog, obj, CosemOperation.Action, method.Index).FirstOrDefault();

        if (rights.Write && curated is not null)
        {
            return [new(key, CosemOperation.Action, method.Index, CosemSendKind.Write, curated.Key, curated.ValueKind, curated.Confirm, false, CosemUiTexts.Run, curated.Shape, curated.Strong)];
        }

        // A method the standard lists itself takes what its own command sends, and some take data of their own: integer 0 would be a guess.
        if (rights.FreeForm && obj.Methods is null && !method.NeedsData)
        {
            return [new(key, CosemOperation.Action, method.Index, CosemSendKind.FreeForm, null, CosemValueKind.ActionZero, true, false, CosemUiTexts.Run)];
        }

        return [];
    }

    private static IEnumerable<CosemCatalogEntry> Entries(CosemCatalog catalog, CosemObjectDefinition obj, CosemOperation operation, byte index) =>
        catalog.Entries.Where(e => e.ClassId == obj.ClassId
            && e.Operation == operation
            && e.Index == index
            && string.Equals(e.Obis, obj.Obis, StringComparison.Ordinal));
}
