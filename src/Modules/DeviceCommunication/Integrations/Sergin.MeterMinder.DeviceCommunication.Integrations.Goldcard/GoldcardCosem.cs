using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;
using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;

/// <summary>
/// The COSEM objects of a Goldcard DCU and the requests offered on them, from "Data Concentrator API with HES" V1.21. An object
/// lists the rows the document names, not those of its class: a DCU answers for no others.
/// </summary>
public static class GoldcardCosem
{
    private const ushort DataClass = 1;
    private const ushort BufferClass = 7;
    private const ushort ImageClass = 18;
    private const ushort LogClass = 49;
    private const string VisibleString = "visible-string";

    /// <summary>The object whose methods act on the DCU as a whole.</summary>
    private const string CommandsObis = "0-0:96.50.0.255";
    private const byte RebootMethod = 0x8B;
    private const byte DeleteMetersMethod = 0x81;

    private const string MeterListObis = "0-0:96.54.1.255";
    private const string ImageTypeObis = "0-128:96.60.0.255";
    private const string ImageObis = "0-128:44.0.0.255";

    // One code for two objects: a log upload of class 49 and the image targets of class 18.
    private const string LogAndTargetsObis = "0-0:25.8.0.255";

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
            [
                Method(DeleteMetersMethod, "delete_meters", GoldcardTexts.MeterDeleteHelp),
                Method(RebootMethod, "reboot", GoldcardTexts.RebootHelp),
            ]),
        Data("meters", MeterListObis, GoldcardTexts.MeterList, "array", isStatic: true, GoldcardShapes.MeterList),
        Data("topology", "0-1:96.1.187.255", GoldcardTexts.Topology, "array", isStatic: false, GoldcardShapes.Topology),
        Data("image-type", ImageTypeObis, GoldcardTexts.ImageType, "structure", isStatic: true, GoldcardShapes.ImageType),
        Buffer("load-profile-1", "1-0:99.1.0.255", GoldcardTexts.LoadProfile1),
        Buffer("load-profile-2", "1-0:99.2.0.255", GoldcardTexts.LoadProfile2),
        Buffer("load-profile-3", "1-0:99.1.1.255", GoldcardTexts.LoadProfile3),
        Buffer("load-profile-4", "1-0:99.1.2.255", GoldcardTexts.LoadProfile4),
        Buffer("load-profile-5", "1-0:99.1.3.255", GoldcardTexts.LoadProfile5),
        Buffer("monthly-billing", "0-0:98.1.0.255", GoldcardTexts.MonthlyBilling),
        Buffer("standard-events", "0-0:99.98.0.255", GoldcardTexts.StandardEvents, GoldcardShapes.StoredEvents),
        Buffer("fraud-events", "0-0:99.98.1.255", GoldcardTexts.FraudEvents, GoldcardShapes.StoredEvents),
        Buffer("relay-events", "0-0:99.98.2.255", GoldcardTexts.RelayEvents, GoldcardShapes.StoredEvents),
        Buffer("grid-events", "0-0:99.98.4.255", GoldcardTexts.GridEvents, GoldcardShapes.StoredEvents),
        new(
            "goldcard.image", ImageClass, 0, ImageObis, GoldcardTexts.ImageTransfer.Key.Value,
            [
                new CosemAttributeDefinition(2, "image_block_size", "double-long-unsigned", true),
                new CosemAttributeDefinition(3, "image_transferred_blocks_status", "bit-string", false),
                new CosemAttributeDefinition(5, "image_transfer_enabled", "boolean", true),
                new CosemAttributeDefinition(6, "image_transfer_status", "enum", false, Shape: GoldcardShapes.ImageStatus),
                new CosemAttributeDefinition(7, "image_to_activate_info", "array", false),
            ],
            [
                Method(1, "image_transfer_initiate", GoldcardTexts.ImageStartHelp),
                Method(2, "image_block_transfer", GoldcardTexts.ImageBlockHelp),
                Method(3, "image_verify", GoldcardTexts.ImageVerifyHelp),
                Method(4, "image_activate", GoldcardTexts.ImageActivateHelp),
            ]),
        new(
            "goldcard.image-targets", ImageClass, 0, LogAndTargetsObis, GoldcardTexts.ImageTargets.Key.Value,
            [
                new CosemAttributeDefinition(3, "image_types", "array", true, Shape: GoldcardShapes.ImageTypes),
                new CosemAttributeDefinition(4, "image_meters", "array", true, Shape: GoldcardShapes.MeterNumbers),
            ]),
        new(
            "goldcard.log", LogClass, 0, LogAndTargetsObis, GoldcardTexts.LogUpload.Key.Value,
            [new CosemAttributeDefinition(6, "upload_url", VisibleString, true)],
            [Method(1, "upload", GoldcardTexts.LogUploadHelp)]),
    ]);

    /// <summary>The names of the classes the page has none for.</summary>
    public static IReadOnlyDictionary<ushort, string> ClassNameKeys { get; } = new Dictionary<ushort, string>
    {
        [ImageClass] = GoldcardTexts.ImageTransferClass.Key.Value,
        [LogClass] = GoldcardTexts.LogUploadClass.Key.Value,
    };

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
        Run("reboot", DataClass, CommandsObis, RebootMethod, GoldcardTexts.Reboot, GoldcardTexts.RebootConfirm, new CosemNull(), strong: true),
        Set("meters", MeterListObis, GoldcardTexts.MeterListSet, GoldcardTexts.MeterListConfirm, GoldcardShapes.MeterList, strong: true),
        Run("meters.delete", DataClass, CommandsObis, DeleteMetersMethod, GoldcardTexts.MeterDelete, GoldcardTexts.MeterDeleteConfirm, GoldcardShapes.MetersToDelete, strong: true),
        Set("log-url", LogAndTargetsObis, GoldcardTexts.LogUrlSet, GoldcardTexts.LogUrlConfirm, GoldcardShapes.LogUrl, strong: false, LogClass, 6),
        Run("log.upload", LogClass, LogAndTargetsObis, 1, GoldcardTexts.LogUploadRun, GoldcardTexts.LogUploadConfirm, GoldcardShapes.LogFile, strong: false),
        Set("image-type", ImageTypeObis, GoldcardTexts.ImageTypeSet, GoldcardTexts.ImageTypeConfirm, GoldcardShapes.ImageType, strong: false),
        Run("image.start", ImageClass, ImageObis, 1, GoldcardTexts.ImageStart, GoldcardTexts.ImageStartConfirm, GoldcardShapes.ImageStart, strong: false),
        Run("image.verify", ImageClass, ImageObis, 3, GoldcardTexts.ImageVerify, GoldcardTexts.ImageVerifyConfirm, null, strong: false),
        Run("image.activate", ImageClass, ImageObis, 4, GoldcardTexts.ImageActivate, GoldcardTexts.ImageActivateConfirm, null, strong: true),
        Set("image-types", LogAndTargetsObis, GoldcardTexts.ImageTypesSet, GoldcardTexts.ImageTypesConfirm, GoldcardShapes.ImageTypes, strong: false, ImageClass, 3),
        Set("image-meters", LogAndTargetsObis, GoldcardTexts.ImageMetersSet, GoldcardTexts.ImageMetersConfirm, GoldcardShapes.MeterNumbers, strong: false, ImageClass, 4),
    ]);

    // A data object with its value alone.
    private static CosemObjectDefinition Data(string key, string obis, TextDefinition name, string dataType, bool isStatic, CosemShape? shape = null) =>
        new($"goldcard.{key}", DataClass, 0, obis, name.Key.Value, [new CosemAttributeDefinition(2, "value", dataType, isStatic, Shape: shape)]);

    // Rows of many meters, read by meter and date alone.
    private static CosemObjectDefinition Buffer(string key, string obis, TextDefinition name, CosemShape? shape = null) =>
        new(
            $"goldcard.{key}", BufferClass, 1, obis, name.Key.Value,
            [new CosemAttributeDefinition(2, "buffer", "array", false, Shape: shape ?? GoldcardShapes.StoredRows, ByMeter: true)]);

    private static CosemMethodDefinition Method(byte index, string name, TextDefinition help) => new(index, name, help.Key.Value);

    // Writes an attribute, the value of a data object unless it says otherwise.
    private static CosemCatalogEntry Set(
        string key, string obis, TextDefinition label, TextDefinition confirm, CosemShape shape, bool strong, ushort classId = DataClass, byte index = 2) =>
        new($"goldcard.{key}.set", classId, obis, CosemOperation.Set, index, CosemValueKind.Shaped, true, label.Key.Value, confirm.Key.Value, shape, strong);

    // Runs a method; one without a shape takes integer 0, as the Blue Book has it.
    private static CosemCatalogEntry Run(string key, ushort classId, string obis, byte method, TextDefinition label, TextDefinition confirm, CosemShape? shape, bool strong) =>
        new(
            $"goldcard.{key}", classId, obis, CosemOperation.Action, method, shape is null ? CosemValueKind.ActionZero : CosemValueKind.Shaped, true,
            label.Key.Value, confirm.Key.Value, shape, strong);
}
