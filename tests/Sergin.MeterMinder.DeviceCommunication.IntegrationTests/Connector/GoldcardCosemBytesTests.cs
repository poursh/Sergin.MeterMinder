using System.Text.Json.Nodes;
using Gurux.DLMS;
using Gurux.DLMS.Enums;
using Sergin.Dlms.Protocols.Wrapper;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Connector;

/// <summary>The examples of the vendor document, byte for byte: what a Goldcard command sends, and the table an answer becomes.</summary>
public sealed class GoldcardCosemBytesTests
{
    private const string Ek = "000102030405060708090A0B0C0D0E0F";
    private const string Ak = "D0D1D2D3D4D5D6D7D8D9DADBDCDDDEDF";
    private const string Gk = "0F0E0D0C0B0A09080706050403020100";
    private const string LlsPassword = "12345678";
    private const string TwoMeters = """
        [
          { "number": "175800006421", "group": "6", "type": "10", "signIn": "1", "secret": "12345678" },
          { "number": "175100000611", "group": "2", "type": "10", "signIn": "2", "secret": {
            "0": "000102030405060708090A0B0C0D0E0F", "1": "0F0E0D0C0B0A09080706050403020100", "2": "D0D1D2D3D4D5D6D7D8D9DADBDCDDDEDF" } }
        ]
        """;

    private const string FirstMeterRow = "0205090C313735383030303036343231" + "0600000006160A1601" + "09083132333435363738";
    private const string SecondMeterRow = "0205090C313735313030303030363131" + "0600000002160A1602";

    private static readonly CosemCell hidden = new(null, null, true);

    // Sections 5.2.3.2, 5.2.3.4, 5.2.7.3 and 5.2.7.4. No example shows a reboot: the OBIS table says null-data.
    [Theory]
    [InlineData("goldcard.meters.set", "49", TwoMeters, "C1014900010000603601FF02000102" + FirstMeterRow + SecondMeterRow
        + "0103" + "020216000910" + Ek + "020216020910" + Ak + "020216010910" + Gk)]
    [InlineData("goldcard.meters.delete", "43", """["175800006421", "175100000611"]""",
        "C3014300010000603200FF810102020A0C3137353830303030363432310A0C313735313030303030363131")]
    [InlineData("goldcard.log-url.set", "46", "\"http://10.101.1.82:8080\"", "C1014600310000190800FF06000A17687474703A2F2F31302E3130312E312E38323A38303830")]
    [InlineData("goldcard.log.upload", "44", "\"1\"", "C3014400310000190800FF01011101")]
    [InlineData("goldcard.reboot", "45", null, "C3014500010000603200FF8B0100")]
    [InlineData("goldcard.image.verify", "45", null, "C30145001200802C0000FF03010F00")]
    [InlineData("goldcard.image.start", "45", """{ "version": "V1.2", "size": "65536" }""", "C30145001200802C0000FF0101020209" + "0456312E32" + "0600010000")]
    [InlineData("goldcard.image-type.set", "45", """{ "kind": "1", "id": "7", "md5": "000102030405060708090A0B0C0D0E0F", "version": "V1.2" }""",
        "C1014500010080603C00FF02000204" + "1601" + "0600000007" + "0910" + Ek + "0A0456312E32")]
    [InlineData("goldcard.image-meters.set", "45", """["175800006421"]""", "C1014500120000190800FF040001010A0C313735383030303036343231")]
    public void A_command_sends_the_documents_bytes(string key, string invokeId, string? json, string expected)
    {
        CosemCatalogEntry entry = GoldcardCosem.Catalog.Find(key)!;
        JsonNode? entered = json is null ? null : JsonNode.Parse(json);
        string value = entry.Shape is { } shape ? CosemShapeWriter.ToXml(shape, entered).Value : CosemData.Integer(0);
        var work = new CosemWork(Guid.CreateVersion7(), Guid.CreateVersion7(), "DCU", entry.Operation, entry.ClassId, entry.Obis, entry.Index, value);

        string request = CosemRequestSender.BuildRequest(work, DateTime.UnixEpoch, invokeId);

        Assert.Equal(expected, Convert.ToHexString(new GXDLMSTranslator(TranslatorOutputType.SimpleXml) { Hex = true }.XmlToPdu(request)));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("16")]
    [InlineData("254")]
    public void Only_a_numbered_log_file_or_all_can_be_asked_for(string file)
        => Assert.True(CosemShapeWriter.ToXml(GoldcardCosem.Catalog.Find("goldcard.log.upload")!.Shape!, JsonValue.Create(file)).IsError);

    // Section 5.2.3.3: the last key of the second meter is empty.
    [Fact]
    public void A_meter_list_answer_shows_no_secret()
    {
        const string answer = "C40141000102" + FirstMeterRow + SecondMeterRow
            + "0104" + "020216000910" + Ek + "020216010910" + Gk + "020216020910" + Ak + "020216030900";
        CosemShape shape = ShapeOf("0-0:96.54.1.255");
        string xml = DataOf(answer);

        CosemShapeTable table = CosemShapeReader.ToTable(shape, xml).Value;
        string stored = CosemShapeSecrets.Hide(shape, xml).Value;

        Assert.Equal(["meter-number", "task-group", "communication-type", "sign-in", "secret"], table.HeaderKeys.Select(Last));
        Assert.Equal([Text("175800006421"), Text("6"), Named("plc"), Named("lls"), hidden], table.Rows[0].Select(Short));
        Assert.Equal([Text("175100000611"), Text("2"), Named("plc"), Named("hls"), hidden], table.Rows[1].Select(Short));
        Assert.Contains(Convert.ToHexString("175100000611"u8), stored, StringComparison.Ordinal);
        Assert.All(
            [Ek, Ak, Gk, LlsPassword, Convert.ToHexString("12345678"u8)], secret => Assert.DoesNotContain(secret, stored, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void An_empty_meter_list_has_no_rows_and_a_meter_without_a_sign_in_says_none()
    {
        CosemShape shape = ShapeOf("0-0:96.54.1.255");

        CosemShapeTable empty = CosemShapeReader.ToTable(shape, DataOf("C40141000100")).Value;
        CosemShapeTable open = CosemShapeReader.ToTable(shape, DataOf("C40141000101" + "0205090C313735383030303036343231" + "0600000001160D1600" + "0100")).Value;

        Assert.Empty(empty.Rows);
        Assert.Equal([Text("175800006421"), Text("1"), Named("rs485"), Named("no-sign-in"), Text(string.Empty)], Assert.Single(open.Rows).Select(Short));
    }

    // Section 5.2.6.2.
    [Fact]
    public void A_topology_answer_is_a_row_per_node()
    {
        const string tail = "110117FFFFFFFF17FFFFFFFF1100";
        CosemShapeTable table = CosemShapeReader.ToTable(ShapeOf("0-1:96.1.187.255"), DataOf(
            "C40142000103"
            + "02080A0B39323130303031363132371202000A08313030303033373011C0" + tail
            + "02080A0B39323130303031363133351203000A08313030303033373011B5" + tail
            + "02080A0B39323130303032333437391204000A0B393231303030313631333511CE" + tail)).Value;

        Assert.Equal(["node", "short-address", "parent", "signal", "node-status", "longitude", "latitude", "phase"], table.HeaderKeys.Select(Last));
        CosemCell[] rest = [Named("joined"), Named("not-set"), Named("not-set"), Named("phase-unknown")];
        Assert.Equal([Text("92100016127"), Text("512"), Text("10000370"), Text("192"), .. rest], table.Rows[0].Select(Short));
        Assert.Equal([Text("92100016135"), Text("768"), Text("10000370"), Text("181"), .. rest], table.Rows[1].Select(Short));
        Assert.Equal([Text("92100023479"), Text("1024"), Text("92100016135"), Text("206"), .. rest], table.Rows[2].Select(Short));
    }

    // Section 5.2.8.2: 11 hourly rows, each a time and four readings of 0.
    [Fact]
    public void A_load_profile_answer_is_a_row_per_record()
    {
        string[] records = ["3A5C", "3A63", "3A68", "3A6B", "3A71", "3A7C", "3A7E", "3A83", "3A8D", "3A92", "3A97"];
        string answer = "C4018100010B" + string.Concat(records.Select((record, hour) =>
            $"020314000000000000{record}0A0836343630313031330205090C07E7041B04{hour:X2}0000FF01A4001700000000170000000017000000001700000000"));

        CosemShapeTable table = CosemShapeReader.ToTable(ShapeOf("1-0:99.1.0.255"), DataOf(answer)).Value;

        Assert.Equal(["record-number", "meter-number", .. Enumerable.Repeat("value-column", 5)], table.HeaderKeys.Select(Last));
        Assert.Equal(11, table.Rows.Count);
        Assert.Equal([Text("14940"), Text("64601013"), Text("2023-04-27 00:00:00"), .. Enumerable.Repeat(Text("0"), 4)], table.Rows[0].Select(Short));
        Assert.Equal([Text("14999"), Text("64601013"), Text("2023-04-27 10:00:00"), .. Enumerable.Repeat(Text("0"), 4)], table.Rows[10].Select(Short));
    }

    // Section 7.2.3, the only bytes of an event: the rows of its push, as the answer of the buffer they come from.
    [Theory]
    [InlineData("0-0:99.98.0.255")]
    [InlineData("0-0:99.98.1.255")]
    [InlineData("0-0:99.98.2.255")]
    [InlineData("0-0:99.98.4.255")]
    public void An_event_answer_is_a_row_per_event(string obis)
    {
        const string meter = "0A0B3932313030333136313437";
        CosemShapeTable table = CosemShapeReader.ToTable(ShapeOf(obis), DataOf(
            "C40181000103"
            + "02041400000000000000D1" + meter + "090C07E60A0B020D0A31008000FF0600000055"
            + "02041400000000000000D2" + meter + "090C07E60A0B020D0B15008000FF060000004F"
            + "02041400000000000000D3" + meter + "090C07E60A0B020D300F008000FF0600000055")).Value;

        Assert.Equal(["record-number", "meter-number", "event-time", "event-code"], table.HeaderKeys.Select(Last));
        Assert.Equal([Text("209"), Text("92100316147"), Text("2022-10-11 13:10:49"), Text("85")], table.Rows[0].Select(Short));
        Assert.Equal([Text("210"), Text("92100316147"), Text("2022-10-11 13:11:21"), Text("79")], table.Rows[1].Select(Short));
        Assert.Equal([Text("211"), Text("92100316147"), Text("2022-10-11 13:48:15"), Text("85")], table.Rows[2].Select(Short));
    }

    private static CosemShape ShapeOf(string obis) => GoldcardCosem.Objects.Objects.Single(item => item.Obis == obis).Attributes!.Single().Shape!;

    /// <summary>The value in a Get response, read as the Connector reads it from the wire.</summary>
    private static string DataOf(string apdu)
        => CosemData.Read(new WrapperMessage(Convert.FromHexString($"000100010001{apdu.Length / 2:X4}{apdu}")).XmlPdu).Value.Data!.ToString();

    private static CosemCell Text(string text) => new(text, null, false);

    private static CosemCell Named(string key) => new(null, key, false);

    private static CosemCell Short(CosemCell cell) => cell with { TextKey = cell.TextKey is { } key ? Last(key) : null };

    private static string Last(string key) => key[(key.LastIndexOf('.') + 1)..];
}
