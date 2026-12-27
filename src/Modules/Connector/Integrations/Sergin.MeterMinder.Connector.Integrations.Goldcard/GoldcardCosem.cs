using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Classes;
using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.Connector.Integrations.Goldcard;

/// <summary>
/// The COSEM objects of a Goldcard DCU and the requests offered on them, from "Data Concentrator API with HES" V1.21. An object
/// lists the rows the document names, not those of its class: a DCU answers for no others.
/// </summary>
public static class GoldcardCosem
{
    private const ushort DataClass = 1;
    private const string VisibleString = "visible-string";

    public static CosemObjectList Objects { get; } = new(
    [
        ClockCosem.Clock,
        Data("serial-number", "0-0:96.1.0.255", GoldcardTexts.SerialNumber, VisibleString, isStatic: true),
        Data("firmware-version", GoldcardDcuStandard.FirmwareVersionObis, GoldcardTexts.FirmwareVersion, VisibleString, isStatic: true),
    ]);

    public static CosemCatalog Catalog { get; } =
        new([ClockCosem.TimeGet, ClockCosem.TimeSetNow, ClockCosem.TimeSet, ClockCosem.TimeZoneSet]);

    // A data object with its value alone.
    private static CosemObjectDefinition Data(string key, string obis, TextDefinition name, string dataType, bool isStatic) =>
        new($"goldcard.{key}", DataClass, 0, obis, name.Key.Value, [new CosemAttributeDefinition(2, "value", dataType, isStatic)]);
}
