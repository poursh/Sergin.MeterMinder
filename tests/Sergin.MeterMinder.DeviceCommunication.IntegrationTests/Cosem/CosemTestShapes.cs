using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Cosem;

/// <summary>Shapes for the tests of the writer, the reader and the hiding rule: a meter list like the one a Goldcard DCU keeps.</summary>
internal static class CosemTestShapes
{
    public const string Password = "S3cretS3cret";
    public const string Key = "000102030405060708090A0B0C0D0E0F";

    private static readonly CosemScalar secretKey = new("octet-string", CosemTextForm.Hex, 16, 16, Secret: true);

    public static CosemStructure MeterRow { get; } = new(
    [
        new("number", "meter.number", new CosemScalar("octet-string", MinLength: 1, MaxLength: 32)),
        new("group", "meter.group", new CosemScalar("double-long-unsigned")),
        new("signIn", "meter.sign-in", new CosemScalar("enum", Choices: [new(0, "none"), new(1, "lls"), new(2, "hls")])),
        new("secret", "meter.secret", new CosemDependent("signIn", new Dictionary<long, CosemShape>
        {
            [0] = new CosemEmptyArray(),
            [1] = new CosemScalar("octet-string", MinLength: 1, MaxLength: 32, Secret: true),
            [2] = new CosemKeyed(
            [
                new(0, "ek", secretKey, true),
                new(2, "ak", secretKey, true),
                new(3, "mk", secretKey, false),
            ]),
        })),
    ]);

    public static CosemList Meters { get; } = new(MeterRow);

    /// <summary>The XML of one meter row; <paramref name="secret"/> is its last element.</summary>
    public static string Row(int signIn, string secret) =>
        $"""<Structure Qty="04"><OctetString Value="3137" /><UInt32 Value="00000006" /><Enum Value="{signIn:X2}" />{secret}</Structure>""";

    public static string Array(params string[] items) => $"""<Array Qty="{items.Length:X2}">{string.Concat(items)}</Array>""";

    public static string Octets(string hex) => $"""<OctetString Value="{hex}" />""";

    public static string KeyItem(int id, string hex) => $"""<Structure Qty="02"><Enum Value="{id:X2}" />{Octets(hex)}</Structure>""";
}
