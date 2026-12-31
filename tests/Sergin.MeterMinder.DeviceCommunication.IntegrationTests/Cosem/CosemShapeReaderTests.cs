using ErrorOr;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Cosem;

/// <summary>A device's answer read as a table by its shape.</summary>
public sealed class CosemShapeReaderTests
{
    private static readonly CosemCell hidden = new(null, null, true);

    [Fact]
    public void An_empty_list_is_a_table_with_no_rows()
    {
        CosemShapeTable table = Read(CosemTestShapes.Meters, "<Array Qty=\"00\" />");

        Assert.Equal(["meter.number", "meter.group", "meter.sign-in", "meter.secret"], table.HeaderKeys);
        Assert.Empty(table.Rows);
    }

    [Fact]
    public void A_meter_list_shows_its_columns_and_never_a_secret()
    {
        CosemShapeTable table = Read(CosemTestShapes.Meters, CosemTestShapes.Array(
            CosemTestShapes.Row(0, "<Array Qty=\"00\" />"),
            CosemTestShapes.Row(1, CosemTestShapes.Octets("3132333435363738")),
            CosemTestShapes.Row(1, "<Hidden />"),
            CosemTestShapes.Row(2, CosemTestShapes.Array(CosemTestShapes.KeyItem(3, ""), CosemTestShapes.KeyItem(0, CosemTestShapes.Key)))));

        Assert.Equal([new CosemCell("17", null, false), new("6", null, false), new(null, "none", false), new("", null, false)], table.Rows[0]);
        Assert.Equal(new CosemCell(null, "lls", false), table.Rows[1][2]);
        Assert.Equal([hidden, hidden, hidden], table.Rows.Skip(1).Select(row => row[3]));
    }

    [Theory]
    [InlineData(null, "7", null)]
    [InlineData("joining", null, "joining")]
    public void An_unknown_choice_shows_the_other_text_or_its_number(string? otherKey, string? text, string? textKey)
        => Assert.Equal(
            new CosemCell(text, textKey, false),
            Read(new CosemScalar("unsigned", Choices: [new(1, "joined")], OtherKey: otherKey), "<UInt8 Value=\"07\" />").Rows[0][0]);

    [Fact]
    public void An_open_structure_has_one_column_per_value()
    {
        var shape = new CosemList(new CosemStructure([new("number", "row.number", new CosemScalar("long64")), new("values", "row.values", new CosemOpen())]));

        CosemShapeTable table = Read(shape, CosemTestShapes.Array(
            """
            <Structure Qty="02"><Int64 Value="0000000000003A5C" />
            <Structure Qty="04"><OctetString Value="07E7041B04010000FF01A400" /><Float32 Value="42280000" /><Float32 Value="FFFFFFFF" /><String Value="x" /></Structure></Structure>
            """,
            """<Structure Qty="02"><Int64 Value="FFFFFFFFFFFFFFFF" /><Structure Qty="01"><Boolean Value="true" /></Structure></Structure>"""));

        Assert.Equal(["row.number", .. Enumerable.Repeat(CosemShapeTextKeys.ValueColumn, 4)], table.HeaderKeys);
        Assert.Equal(
            [
                new CosemCell("14940", null, false), new("2023-04-27 01:00:00", null, false), new("42", null, false),
                new(null, CosemShapeTextKeys.NotSet, false), new("x", null, false),
            ],
            table.Rows[0]);
        CosemCell blank = new("", null, false);
        Assert.Equal([new CosemCell("-1", null, false), new("true", null, false), blank, blank, blank], table.Rows[1]);
    }

    [Fact]
    public void A_float_of_all_ones_is_not_set()
    {
        Assert.Equal(new CosemCell(null, CosemShapeTextKeys.NotSet, false), Read(new CosemScalar("float32"), "<Float32 Value=\"FFFFFFFF\" />").Rows[0][0]);
        Assert.Equal(new CosemCell("51.5", null, false), Read(new CosemScalar("float32"), "<Float32 Value=\"424E0000\" />").Rows[0][0]);
    }

    [Theory]
    [InlineData("visible-string", CosemTextForm.Ascii, "<String Value=\"GCED90000005\" />", "GCED90000005")]
    [InlineData("utf8-string", CosemTextForm.Utf8, "<StringUTF8 Value=\"é\" />", "é")]
    [InlineData("octet-string", CosemTextForm.Hex, "<OctetString Value=\"0a0B\" />", "0A0B")]
    [InlineData("octet-string", CosemTextForm.Ascii, "<OctetString Value=\"0A0B\" />", "0A0B")]
    [InlineData("visible-string", CosemTextForm.Ascii, "<OctetString Value=\"3137\" />", "17")]
    [InlineData("enum", CosemTextForm.Ascii, "<UInt8 Value=\"02\" />", "2")]
    public void A_text_or_number_reads_in_the_types_a_device_may_use(string dataType, CosemTextForm form, string xml, string text)
        => Assert.Equal(new CosemCell(text, null, false), Read(new CosemScalar(dataType, form), xml).Rows[0][0]);

    [Theory]
    [InlineData("<OctetString Value=\"3137\" />")]
    [InlineData("<Array Qty=\"01\"><OctetString Value=\"3137\" /></Array>")]
    [InlineData("<Array Qty=\"01\"")]
    [InlineData("")]
    public void An_answer_of_another_shape_is_an_error(string xml)
        => Assert.True(CosemShapeReader.ToTable(CosemTestShapes.Meters, xml).IsError);

    private static CosemShapeTable Read(CosemShape shape, string xml)
    {
        ErrorOr<CosemShapeTable> table = CosemShapeReader.ToTable(shape, xml);
        Assert.False(table.IsError, table.IsError ? table.FirstError.Description : null);

        return table.Value;
    }
}
