using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;
using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;

/// <summary>
/// What the values of a Goldcard DCU are made of. Where the text of the vendor document and the bytes of its examples differ,
/// the bytes are followed: the task group is unsigned, the phase is no enum, and a delete takes a structure.
/// </summary>
internal static class GoldcardShapes
{
    private const string VisibleString = "visible-string";
    private const string OctetString = "octet-string";
    private const string DoubleLongUnsigned = "double-long-unsigned";
    private const string Unsigned = "unsigned";
    private const string Enum = "enum";
    private const int AllLogFiles = 255;

    // The document limits neither; a number behind the DCU is an address of at most 32 bytes.
    private const int MaxMeterNumber = 32;
    private const int MaxVersion = 48;

    private static readonly CosemScalar key = new(OctetString, CosemTextForm.Hex, 16, 16, Secret: true);

    /// <summary>Several meters by their numbers.</summary>
    public static CosemList MeterNumbers { get; } = new(new CosemScalar(VisibleString, MinLength: 1, MaxLength: MaxMeterNumber));

    /// <summary>The meters to delete. The document says array, and its bytes are a structure.</summary>
    public static CosemList MetersToDelete { get; } = MeterNumbers with { AsStructure = true };

    /// <summary>The meters the DCU reads, with what it signs in to each of them with.</summary>
    public static CosemList MeterList { get; } = new(new CosemStructure(
    [
        Field("number", GoldcardValueTexts.MeterNumber, new CosemScalar(OctetString, MinLength: 1, MaxLength: MaxMeterNumber)),
        Field("group", GoldcardValueTexts.TaskGroup, new CosemScalar(DoubleLongUnsigned)),
        Field("type", GoldcardValueTexts.CommunicationType, new CosemScalar(Enum, Choices:
        [
            Choice(10, GoldcardValueTexts.Plc), Choice(11, GoldcardValueTexts.Rf), Choice(13, GoldcardValueTexts.Rs485),
        ])),
        Field("signIn", GoldcardValueTexts.SignIn, new CosemScalar(Enum, Choices:
        [
            Choice(0, GoldcardValueTexts.NoSignIn), Choice(1, GoldcardValueTexts.Lls), Choice(2, GoldcardValueTexts.Hls),
        ])),
        Field("secret", GoldcardValueTexts.Secret, new CosemDependent("signIn", new Dictionary<long, CosemShape>
        {
            [0] = new CosemEmptyArray(),
            [1] = new CosemScalar(OctetString, MinLength: 1, MaxLength: 32, Secret: true),

            // In the order of the document's example.
            [2] = new CosemKeyed(
            [
                new CosemKeyedItem(0, KeyOf(GoldcardValueTexts.EncryptionKey), key, true),
                new CosemKeyedItem(2, KeyOf(GoldcardValueTexts.AuthenticationKey), key, true),
                new CosemKeyedItem(1, KeyOf(GoldcardValueTexts.BroadcastKey), key, true),
                new CosemKeyedItem(3, KeyOf(GoldcardValueTexts.MasterKey), key, false),
            ]),
        })),
    ]));

    /// <summary>The nodes of the DCU's network.</summary>
    public static CosemList Topology { get; } = new(new CosemStructure(
    [
        Field("node", GoldcardValueTexts.Node, new CosemScalar(VisibleString)),
        Field("shortAddress", GoldcardValueTexts.ShortAddress, new CosemScalar("long-unsigned")),
        Field("parent", GoldcardValueTexts.Parent, new CosemScalar(VisibleString)),
        Field("signal", GoldcardValueTexts.Signal, new CosemScalar(Unsigned)),
        Field("status", GoldcardValueTexts.NodeStatus, new CosemScalar(Unsigned, Choices: [Choice(1, GoldcardValueTexts.Joined)], OtherKey: KeyOf(GoldcardValueTexts.Joining))),
        Field("longitude", GoldcardValueTexts.Longitude, new CosemScalar("float32")),
        Field("latitude", GoldcardValueTexts.Latitude, new CosemScalar("float32")),
        Field("phase", GoldcardValueTexts.Phase, new CosemScalar(Unsigned, Choices:
        [
            Choice(0, GoldcardValueTexts.PhaseUnknown), Choice(1, GoldcardValueTexts.PhaseA), Choice(2, GoldcardValueTexts.PhaseB), Choice(3, GoldcardValueTexts.PhaseC),
        ])),
    ]));

    /// <summary>The rows of a stored reading buffer. The document names none of their values.</summary>
    public static CosemList StoredRows { get; } = new(new CosemStructure(
    [
        Field("record", GoldcardValueTexts.RecordNumber, new CosemScalar("long64")),
        Field("meter", GoldcardValueTexts.MeterNumber, new CosemScalar(VisibleString)),
        Field("values", GoldcardValueTexts.Values, new CosemOpen()),
    ]));

    /// <summary>The rows of an event buffer, as the document gives an event: four values side by side.</summary>
    public static CosemList StoredEvents { get; } = new(new CosemStructure(
    [
        Field("record", GoldcardValueTexts.RecordNumber, new CosemScalar("long64")),
        Field("meter", GoldcardValueTexts.MeterNumber, new CosemScalar(VisibleString)),
        Field("time", GoldcardValueTexts.EventTime, new CosemScalar("octet-string")),
        Field("code", GoldcardValueTexts.EventCode, new CosemScalar("double-long-unsigned")),
    ]));

    public static CosemScalar LogUrl { get; } = new(VisibleString, CosemTextForm.HttpUrl, 1, 128);

    /// <summary>A log file by its number, or all of them.</summary>
    public static CosemScalar LogFile { get; } = new(Unsigned, Choices:
    [
        Choice(1, GoldcardValueTexts.LogFile1), Choice(2, GoldcardValueTexts.LogFile2), Choice(3, GoldcardValueTexts.LogFile3),
        Choice(4, GoldcardValueTexts.LogFile4), Choice(5, GoldcardValueTexts.LogFile5), Choice(6, GoldcardValueTexts.LogFile6),
        Choice(7, GoldcardValueTexts.LogFile7), Choice(8, GoldcardValueTexts.LogFile8), Choice(9, GoldcardValueTexts.LogFile9),
        Choice(10, GoldcardValueTexts.LogFile10), Choice(11, GoldcardValueTexts.LogFile11), Choice(12, GoldcardValueTexts.LogFile12),
        Choice(13, GoldcardValueTexts.LogFile13), Choice(14, GoldcardValueTexts.LogFile14), Choice(15, GoldcardValueTexts.LogFile15),
        Choice(AllLogFiles, GoldcardValueTexts.AllLogFiles),
    ]);

    /// <summary>What the next firmware file is, and what it is for.</summary>
    public static CosemStructure ImageType { get; } = new(
    [
        Field("kind", GoldcardValueTexts.ImageKind, new CosemScalar(Enum, Choices:
        [
            Choice(0, GoldcardValueTexts.ForMeter), Choice(1, GoldcardValueTexts.ForDcu),
            Choice(2, GoldcardValueTexts.ForMeterModem), Choice(3, GoldcardValueTexts.ForDcuModem),
        ])),
        Field("id", GoldcardValueTexts.ImageId, new CosemScalar(DoubleLongUnsigned)),
        Field("md5", GoldcardValueTexts.Md5, new CosemScalar(OctetString, CosemTextForm.Hex, 16, 16)),
        Field("version", GoldcardValueTexts.ImageVersion, new CosemScalar(VisibleString, MinLength: 1, MaxLength: MaxVersion)),
    ]);

    public static CosemStructure ImageStart { get; } = new(
    [
        Field("version", GoldcardValueTexts.ImageVersion, new CosemScalar(OctetString, MinLength: 1, MaxLength: MaxVersion)),
        Field("size", GoldcardValueTexts.ImageSize, new CosemScalar(DoubleLongUnsigned, Min: 1)),
    ]);

    public static CosemScalar ImageStatus { get; } = new(Enum, Choices:
    [
        Choice(0, GoldcardValueTexts.ImageNotStarted), Choice(1, GoldcardValueTexts.ImageStarted), Choice(2, GoldcardValueTexts.ImageVerifying),
        Choice(3, GoldcardValueTexts.ImageVerified), Choice(4, GoldcardValueTexts.ImageVerifyFailed), Choice(5, GoldcardValueTexts.ImageActivating),
        Choice(6, GoldcardValueTexts.ImageActivated), Choice(7, GoldcardValueTexts.ImageActivateFailed),
    ]);

    /// <summary>Several image types. The document gives them no element type, so a visible string is assumed.</summary>
    public static CosemList ImageTypes { get; } = new(new CosemScalar(VisibleString, MinLength: 1, MaxLength: MaxVersion));

    private static CosemField Field(string name, TextDefinition label, CosemShape shape) => new(name, KeyOf(label), shape);

    private static CosemChoice Choice(long value, TextDefinition label) => new(value, KeyOf(label));

    private static string KeyOf(TextDefinition text) => text.Key.Value;
}
