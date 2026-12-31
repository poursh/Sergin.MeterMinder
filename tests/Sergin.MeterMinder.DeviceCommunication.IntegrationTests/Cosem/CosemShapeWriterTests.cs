using System.Globalization;
using System.Text.Json.Nodes;
using ErrorOr;
using Gurux.DLMS;
using Gurux.DLMS.Enums;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Cosem;

/// <summary>An entered value (JSON) written as a data element by its shape.</summary>
public sealed class CosemShapeWriterTests
{
    private static readonly CosemScalar text = new("visible-string", MaxLength: 48);
    private static readonly CosemScalar port = new("long-unsigned", Min: 1, Max: 65535);
    private static readonly CosemScalar key = new("octet-string", CosemTextForm.Hex, 16, 16);
    private static readonly CosemScalar url = new("visible-string", CosemTextForm.HttpUrl, 1, 128);
    private static readonly CosemScalar utf8 = new("utf8-string", CosemTextForm.Utf8, 1, 48);
    private static readonly CosemScalar choice = new("enum", Choices: [new(10, "plc"), new(11, "rf")]);

    public static TheoryData<CosemScalar, string, string> Accepted => new()
    {
        { text, "internet", "<String Value=\"internet\" />" },
        { text, "", "<String Value=\"\" />" },
        { text, "a&b\"c", "<String Value=\"a&amp;b&quot;c\" />" },
        { port, "4059", "<UInt16 Value=\"0FDB\" />" },
        { key, CosemTestShapes.Key.ToLowerInvariant(), $"<OctetString Value=\"{CosemTestShapes.Key}\" />" },
        { url, "http://10.101.1.82:8080", "<String Value=\"http://10.101.1.82:8080\" />" },
        { url, "https://hes.example/logs", "<String Value=\"https://hes.example/logs\" />" },
        { utf8, "é", "<StringUTF8 Value=\"é\" />" },
        { choice, "11", "<Enum Value=\"0B\" />" },
        { new CosemScalar("octet-string"), "17", "<OctetString Value=\"3137\" />" },
    };

    public static TheoryData<CosemScalar, string?> Refused => new()
    {
        { port, "65536" },
        { port, "0" },
        { port, "" },
        { port, null },
        { port, "4 059" },
        { key, "000102030405060708090A0B0C0D0E" },
        { key, "zz0102030405060708090A0B0C0D0E0F" },
        { key, "00010" },
        { url, "ftp://x" },
        { url, "10.0.0.1" },
        { url, "http://" },
        { url, "http://a b" },
        { text, null },
        { text, "é" },
        { text, "line\nbreak" },
        { text, new string('a', 49) },
        { utf8, "" },
        { utf8, "a\u0007" },
        { utf8, "\uD800" },
        { choice, "12" },
        { new CosemScalar("float32"), "1" },
    };

    [Theory]
    [MemberData(nameof(Accepted))]
    public void A_scalar_is_written_in_its_type(CosemScalar shape, string entered, string xml)
    {
        ErrorOr<string> written = CosemShapeWriter.ToXml(shape, JsonValue.Create(entered));

        Assert.False(written.IsError, written.IsError ? written.FirstError.Description : null);
        Assert.Equal(xml, written.Value);
    }

    [Theory]
    [MemberData(nameof(Refused))]
    public void A_scalar_out_of_its_limits_is_refused(CosemScalar shape, string? entered)
        => Assert.Equal(CosemShapeWriter.RootPath, Assert.Single(CosemShapeWriter.ToXml(shape, JsonValue.Create(entered)).Errors).Code);

    [Fact]
    public void A_dependent_field_follows_its_sibling()
    {
        ErrorOr<string> written = CosemShapeWriter.ToXml(CosemTestShapes.Meters, JsonNode.Parse(
            $$"""
            [
              { "number": "17", "group": "6", "signIn": "0" },
              { "number": "17", "group": "6", "signIn": "1", "secret": "12345678" },
              { "number": "17", "group": "6", "signIn": "2", "secret": { "3": "{{CosemTestShapes.Key}}", "2": "{{CosemTestShapes.Key}}", "0": "{{CosemTestShapes.Key}}" } }
            ]
            """));

        Assert.False(written.IsError, written.IsError ? written.FirstError.Description : null);
        Assert.Equal(
            CosemTestShapes.Array(
                CosemTestShapes.Row(0, "<Array Qty=\"00\" />"),
                CosemTestShapes.Row(1, CosemTestShapes.Octets("3132333435363738")),
                CosemTestShapes.Row(2, CosemTestShapes.Array(
                    CosemTestShapes.KeyItem(0, CosemTestShapes.Key), CosemTestShapes.KeyItem(2, CosemTestShapes.Key), CosemTestShapes.KeyItem(3, CosemTestShapes.Key)))),
            written.Value);
    }

    [Fact]
    public void A_missing_required_key_is_refused_at_its_path()
    {
        ErrorOr<string> written = CosemShapeWriter.ToXml(CosemTestShapes.Meters, JsonNode.Parse(
            $$"""
            [
              { "number": "17", "group": "6", "signIn": "0" },
              { "number": "17", "group": "6", "signIn": "2", "secret": { "2": "{{CosemTestShapes.Key}}" } }
            ]
            """));

        Assert.Equal("[1].secret.0", Assert.Single(written.Errors).Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData(""", "3": "" """)]
    [InlineData(""", "3": null""")]
    public void An_optional_key_left_out_is_not_written(string master)
    {
        ErrorOr<string> written = CosemShapeWriter.ToXml(CosemTestShapes.MeterRow, JsonNode.Parse(
            $$"""{ "number": "17", "group": "6", "signIn": "2", "secret": { "0": "{{CosemTestShapes.Key}}", "2": "{{CosemTestShapes.Key}}"{{master}} } }"""));

        Assert.False(written.IsError, written.IsError ? written.FirstError.Description : null);
        Assert.DoesNotContain("<Enum Value=\"03\" />", written.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_wrong_field_is_named()
    {
        ErrorOr<string> written = CosemShapeWriter.ToXml(
            CosemTestShapes.Meters, JsonNode.Parse("""[ { "number": "", "group": "x", "signIn": "1", "secret": "" }, "17", { "number": "1", "group": "1", "signIn": "9" } ]"""));

        Assert.Equal(["[0].number", "[0].group", "[0].secret", "[1]", "[2].signIn"], written.Errors.Select(error => error.Code));
    }

    [Theory]
    [InlineData("""{ "number": "17", "group": "6", "signIn": "0", "secret": "S3cretS3cret" }""", "secret")]
    [InlineData("""{ "number": "17", "group": "6", "signIn": "0", "other": "S3cretS3cret" }""", "$")]
    [InlineData("""{ "number": "17", "group": "6", "signIn": "2", "secret": { "0": "S3cretS3cret", "2": "S3cretS3cret" } }""", "secret.0")]
    [InlineData("""{ "number": "17", "group": "S3cretS3cret", "signIn": "0" }""", "group")]
    [InlineData("""{ "number": { "a": "S3cretS3cret" }, "group": "6", "signIn": "0" }""", "number")]
    [InlineData("""{ "number": "17", "group": "6", "signIn": "2", "secret": "S3cretS3cret" }""", "secret")]
    public void An_error_never_quotes_the_value(string json, string path)
    {
        ErrorOr<string> written = CosemShapeWriter.ToXml(CosemTestShapes.MeterRow, JsonNode.Parse(json));

        Assert.True(written.IsError);
        Assert.Equal(path, written.FirstError.Code);
        Assert.All(written.Errors, error =>
        {
            Assert.DoesNotContain(CosemTestShapes.Password, error.Description, StringComparison.OrdinalIgnoreCase);
            Assert.Null(error.Metadata);
        });
    }

    [Fact]
    public void A_list_may_be_written_as_a_structure()
        => Assert.Equal(
            "<Structure Qty=\"02\"><String Value=\"1\" /><String Value=\"2\" /></Structure>",
            CosemShapeWriter.ToXml(new CosemList(new CosemScalar("visible-string"), AsStructure: true), JsonNode.Parse("""["1", "2"]""")).Value);

    // An empty list could be taken for "all" by a device that deletes, or empty the list it keeps.
    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    public void A_list_without_items_is_refused(string json)
        => Assert.Equal(CosemShapeWriter.RootPath, Assert.Single(CosemShapeWriter.ToXml(CosemTestShapes.Meters, JsonNode.Parse(json)).Errors).Code);

    [Fact]
    public void Null_data_and_an_empty_array_take_no_value()
    {
        Assert.Equal("<None />", CosemShapeWriter.ToXml(new CosemNull(), null).Value);
        Assert.Equal("<Array Qty=\"00\" />", CosemShapeWriter.ToXml(new CosemEmptyArray(), null).Value);
        Assert.True(CosemShapeWriter.ToXml(new CosemNull(), JsonValue.Create("1")).IsError);
        Assert.True(CosemShapeWriter.ToXml(new CosemOpen(), null).IsError);
    }

    // The meters a DCU keeps go in one request, so the count of an array passes one byte.
    [Theory]
    [InlineData(127, "7F")]
    [InlineData(128, "8180")]
    [InlineData(300, "82012C")]
    public void A_long_list_goes_out_with_its_whole_count(int count, string length)
    {
        var numbers = new JsonArray([.. Enumerable.Range(0, count).Select(i => JsonValue.Create(i.ToString(CultureInfo.InvariantCulture)))]);
        string xml = CosemShapeWriter.ToXml(new CosemList(new CosemScalar("long-unsigned")), numbers).Value;

        byte[] pdu = new GXDLMSTranslator(TranslatorOutputType.SimpleXml) { Hex = true }.XmlToPdu(
            $"""
            <SetRequest><SetRequestNormal><InvokeIdAndPriority Value="C1" /><AttributeDescriptor><ClassId Value="0001" />
            <InstanceId Value="0000603200FF" /><AttributeId Value="02" /></AttributeDescriptor><Value>{xml}</Value></SetRequestNormal></SetRequest>
            """);

        Assert.Contains($"01{length}120000120001", Convert.ToHexString(pdu), StringComparison.Ordinal);
        Assert.EndsWith((count - 1).ToString("X4", CultureInfo.InvariantCulture), Convert.ToHexString(pdu), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<None />")]
    [InlineData("<StringUTF8 Value=\"é\" />")]
    public void A_written_value_is_one_data_element(string xml) => Assert.False(CosemData.ParseSingle(xml).IsError);
}
