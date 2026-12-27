using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Shapes;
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

    /// <summary>The object whose methods act on the DCU as a whole.</summary>
    private const string CommandsObis = "0-0:96.50.0.255";
    private const byte RebootMethod = 0x8B;

    // The document gives a length to the mobile settings only; the others take the same.
    private static readonly CosemScalar mobile = new(VisibleString, MaxLength: 48);
    private static readonly CosemScalar mobileSecret = new(VisibleString, MaxLength: 48, Secret: true);
    private static readonly CosemScalar address = new(VisibleString, MinLength: 1, MaxLength: 48);
    private static readonly CosemScalar port = new("long-unsigned", Min: 1, Max: ushort.MaxValue);
    private static readonly CosemScalar heartbeat = new("utf8-string", CosemTextForm.Utf8, 1, 48);

    public static CosemObjectList Objects { get; } = new(
    [
        ClockCosem.Clock,
        Data("serial-number", "0-0:96.1.0.255", GoldcardTexts.SerialNumber, VisibleString, isStatic: true),
        Data("firmware-version", GoldcardDcuStandard.FirmwareVersionObis, GoldcardTexts.FirmwareVersion, VisibleString, isStatic: true),
        Data("backup-address", "0-0:96.50.21.255", GoldcardTexts.BackupAddress, VisibleString, isStatic: true),
        Data("backup-port", "0-0:96.50.22.255", GoldcardTexts.BackupPort, "long-unsigned", isStatic: true),
        Data("hes-address", "0-0:96.50.23.255", GoldcardTexts.HesAddress, VisibleString, isStatic: true),
        Data("hes-port", "0-0:96.50.24.255", GoldcardTexts.HesPort, "long-unsigned", isStatic: true),
        Data("apn", "0-0:96.50.25.255", GoldcardTexts.Apn, VisibleString, isStatic: true),
        Data("gprs-user", "0-0:96.50.29.255", GoldcardTexts.GprsUser, VisibleString, isStatic: true),
        Data("gprs-password", "0-0:96.50.30.255", GoldcardTexts.GprsPassword, VisibleString, isStatic: true, mobileSecret),
        Data("heartbeat", "0-0:96.50.37.255", GoldcardTexts.Heartbeat, "utf8-string", isStatic: true),
        new(
            "goldcard.commands", DataClass, 0, CommandsObis, GoldcardTexts.Commands.Key.Value, [],
            [new CosemMethodDefinition(RebootMethod, "reboot", GoldcardTexts.RebootHelp.Key.Value)]),
    ]);

    public static CosemCatalog Catalog { get; } = new(
    [
        ClockCosem.TimeGet, ClockCosem.TimeSetNow, ClockCosem.TimeSet, ClockCosem.TimeZoneSet,
        Set("backup-address", "0-0:96.50.21.255", GoldcardTexts.BackupAddressSet, GoldcardTexts.BackupAddressConfirm, address, strong: true),
        Set("backup-port", "0-0:96.50.22.255", GoldcardTexts.BackupPortSet, GoldcardTexts.BackupPortConfirm, port, strong: true),
        Set("hes-address", "0-0:96.50.23.255", GoldcardTexts.HesAddressSet, GoldcardTexts.HesAddressConfirm, address, strong: true),
        Set("hes-port", "0-0:96.50.24.255", GoldcardTexts.HesPortSet, GoldcardTexts.HesPortConfirm, port, strong: true),
        Set("apn", "0-0:96.50.25.255", GoldcardTexts.ApnSet, GoldcardTexts.ApnConfirm, mobile, strong: true),
        Set("gprs-user", "0-0:96.50.29.255", GoldcardTexts.GprsUserSet, GoldcardTexts.GprsUserConfirm, mobile, strong: true),
        Set("gprs-password", "0-0:96.50.30.255", GoldcardTexts.GprsPasswordSet, GoldcardTexts.GprsPasswordConfirm, mobileSecret, strong: true),
        Set("heartbeat", "0-0:96.50.37.255", GoldcardTexts.HeartbeatSet, GoldcardTexts.HeartbeatConfirm, heartbeat, strong: false),
        Run("reboot", CommandsObis, RebootMethod, GoldcardTexts.Reboot, GoldcardTexts.RebootConfirm, new CosemNull(), strong: true),
    ]);

    // A data object with its value alone.
    private static CosemObjectDefinition Data(string key, string obis, TextDefinition name, string dataType, bool isStatic, CosemShape? shape = null) =>
        new($"goldcard.{key}", DataClass, 0, obis, name.Key.Value, [new CosemAttributeDefinition(2, "value", dataType, isStatic, Shape: shape)]);

    // Writes the value of a data object.
    private static CosemCatalogEntry Set(string key, string obis, TextDefinition label, TextDefinition confirm, CosemShape shape, bool strong) =>
        new($"goldcard.{key}.set", DataClass, obis, CosemOperation.Set, 2, CosemValueKind.Shaped, true, label.Key.Value, confirm.Key.Value, shape, strong);

    private static CosemCatalogEntry Run(string key, string obis, byte method, TextDefinition label, TextDefinition confirm, CosemShape shape, bool strong) =>
        new($"goldcard.{key}", DataClass, obis, CosemOperation.Action, method, CosemValueKind.Shaped, true, label.Key.Value, confirm.Key.Value, shape, strong);
}
