using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The page's reading of a meter's answer, from the bare data element the Connector stores: the clock as the meter reports it
/// (with the UTC time only when the deviation is specified), and the disconnect control's output and control states. No database.
/// </summary>
public sealed class CosemResultFormatterTests
{
    private const string ClockGet = "clock.time.get";

    [Fact]
    public void The_texts_a_table_uses_on_its_own_are_declared()
    {
        Assert.Equal(CosemShapeTextKeys.NotSet, CosemUiTexts.NotSet.Key);
        Assert.Equal(CosemShapeTextKeys.Hidden, CosemUiTexts.Hidden.Key);
        Assert.Equal(CosemShapeTextKeys.ValueColumn, CosemUiTexts.ValueColumn.Key);
    }

    [Fact]
    public void Clock_with_deviation_shows_utc()
    {
        // UTC+03:30 is deviation -210 (Blue Book: UTC = local + deviation).
        string xml = Clock(new CosemDateTime(new DateTime(2026, 12, 13, 10, 42, 2, DateTimeKind.Unspecified), -210, 0x00));

        string shown = CosemResultFormatter.Format(ClockGet, xml);

        Assert.Equal("2026-12-13 10:42:02, deviation −210, status 0x00 (UTC 2026-12-13 07:12:02)", shown);
    }

    // Review Focus 5: 0x8000 is "not specified", so there is no UTC time to show.
    [Fact]
    public void Clock_without_deviation_has_no_utc()
    {
        string xml = Clock(new CosemDateTime(new DateTime(2028, 2, 29, 23, 59, 59, DateTimeKind.Unspecified), null, 0x80));

        string shown = CosemResultFormatter.Format(ClockGet, xml);

        Assert.Equal("2028-02-29 23:59:59, deviation not specified, status 0x80", shown);
        Assert.DoesNotContain("UTC", shown, StringComparison.Ordinal);
    }

    [Fact]
    public void Output_state_false_is_Disconnected()
    {
        Assert.Equal("Disconnected", CosemResultFormatter.Format("disconnect.output-state.get", """<Boolean Value="false" />"""));
        Assert.Equal("Connected", CosemResultFormatter.Format("disconnect.output-state.get", """<Boolean Value="true" />"""));
    }

    [Fact]
    public void Control_state_2_is_Ready_for_reconnection()
    {
        Assert.Equal("Ready for reconnection", CosemResultFormatter.Format("disconnect.control-state.get", """<Enum Value="02" />"""));
        Assert.Equal("Disconnected", CosemResultFormatter.Format("disconnect.control-state.get", """<Enum Value="00" />"""));
        Assert.Equal("Connected", CosemResultFormatter.Format("disconnect.control-state.get", """<Enum Value="01" />"""));
    }

    // A free-form answer, or one the formatter cannot read, is shown as the meter sent it.
    [Fact]
    public void Free_form_or_unreadable_answer_is_shown_raw()
    {
        const string xml = """<UInt32 Value="0000002A" />""";

        Assert.Equal(xml, CosemResultFormatter.Format(null, xml));
        Assert.Equal("""<OctetString Value="00" />""", CosemResultFormatter.Format(ClockGet, """<OctetString Value="00" />"""));
    }

    // The value formatter: by data type, not by catalog entry.
    [Fact]
    public void Long_shows_decimal()
    {
        Assert.Equal("-210", Value(3, 2, """<Int16 Value="FF2E" />""").Text);
        Assert.Equal("42", Value(1, 2, """<UInt32 Value="0000002A" />""").Text);
    }

    [Fact]
    public void Scal_unit_shows_scaler_and_unit_name()
    {
        Assert.Equal("{0, Wh}", Value(3, 3, """<Structure Qty="02"><Int8 Value="00" /><Enum Value="1E" /></Structure>""").Text);
        Assert.Equal("{-3, 231}", Value(3, 3, """<Structure Qty="02"><Int8 Value="FD" /><Enum Value="E7" /></Structure>""").Text);
    }

    [Fact]
    public void Register_value_is_scaled()
    {
        string? scaled = CosemValueFormatter.Scaled(
            """<UInt32 Value="00BE7D3E" />""", """<Structure Qty="02"><Int8 Value="FD" /><Enum Value="1E" /></Structure>""", Localizer);

        Assert.Equal("12483.902 Wh", scaled);
    }

    [Fact]
    public void Object_list_becomes_table_with_headers()
    {
        const string xml = """
            <Array Qty="01"><Structure Qty="04"><UInt16 Value="0008" /><UInt8 Value="00" /><OctetString Value="0000010000FF" />
            <Structure Qty="02"><Array Qty="02"><Structure Qty="02"><Int8 Value="01" /><Enum Value="01" /></Structure>
            <Structure Qty="02"><Int8 Value="02" /><Enum Value="03" /></Structure></Array><Array Qty="01"><Structure Qty="02"><Int8 Value="01" /><Enum Value="01" /></Structure></Array></Structure></Structure></Array>
            """;

        CosemValueView view = Value(15, 2, xml);

        Assert.NotNull(view.Table);
        Assert.Equal(["class_id", "version", "logical_name", "access_rights"], view.Table.Headers);
        Assert.Equal(["8", "0", "0-0:1.0.0.255", "2 attributes, 1 methods"], view.Table.Rows[0]);
        Assert.True(view.Large);
    }

    [Fact]
    public void Capture_objects_become_table()
    {
        const string xml = """
            <Array Qty="01"><Structure Qty="04"><UInt16 Value="0008" /><OctetString Value="0000010000FF" /><Int8 Value="02" /><UInt16 Value="0000" /></Structure></Array>
            """;

        CosemValueView view = Value(7, 3, xml);

        Assert.Equal(["class_id", "logical_name", "attribute_index", "data_index"], view.Table!.Headers);
        Assert.Equal(["8", "0-0:1.0.0.255", "2", "0"], view.Table.Rows[0]);
    }

    private const string CompressedRows = """
        <Array Qty="02"><Structure Qty="02"><OctetString Value="07EA0C0D07171E0000800000" /><UInt32 Value="00000007" /></Structure><Structure Qty="02"><None /><None /></Structure></Array>
        """;

    [Fact]
    public void A_profiles_left_out_cells_are_filled_in()
    {
        CosemValueView view = CosemValueFormatter.Format(7, 2, CompressedRows, Localizer, layout: new CosemProfileLayout([true, false], 900));

        Assert.Equal(["2026-12-13 23:45:00, deviation not specified, status 0x00", "7"], view.Table!.Rows[1]);
        Assert.Equal("2 cells the meter left out are filled in from the row before.", view.Note);
        Assert.Equal(CompressedRows, view.RawXml);
    }

    [Fact]
    public void A_time_that_cannot_be_worked_out_reads_not_sent_and_says_why()
    {
        CosemValueView view = Value(7, 2, CompressedRows);

        Assert.Equal(["not sent", "7"], view.Table!.Rows[1]);
        Assert.Equal(
            "1 cells the meter left out are filled in from the row before. "
            + "1 times the meter left out are not known. Read capture_objects and capture_period of this profile: its newest rows then show them.",
            view.Note);
    }

    // Nothing says that null-data means "as before" anywhere but in a profile's buffer.
    [Fact]
    public void Null_in_another_list_is_not_filled_in()
    {
        CosemValueView view = Value(1, 2, CompressedRows);

        Assert.Equal(["<None />", "<None />"], view.Table!.Rows[1]);
        Assert.Null(view.Note);
    }

    [Fact]
    public void Logical_name_shows_obis()
    {
        Assert.Equal("1-0:1.8.0.255", Value(3, 1, """<OctetString Value="0100010800FF" />""").Text);
    }

    private static readonly CosemList points = new(new CosemStructure(
    [
        new("name", "point.name", new CosemScalar("octet-string")),
        new("key", "point.key", new CosemScalar("octet-string", Secret: true)),
        new("height", "point.height", new CosemScalar("float32")),
        new("rest", "point.rest", new CosemOpen()),
    ]));

    private const string Point = """
        <Array Qty="01"><Structure Qty="04"><OctetString Value="4131" /><Hidden /><Float32 Value="FFFFFFFF" />
        <Structure Qty="02"><UInt8 Value="05" /><UInt8 Value="06" /></Structure></Structure></Array>
        """;

    // Texts nobody declared show as their keys.
    [Fact]
    public void An_answer_with_a_shape_is_a_table_under_its_headers()
    {
        CosemValueView view = CosemValueFormatter.Format(1, 2, Point, Localizer, points);

        Assert.Equal(["point.name", "point.key", "point.height", "Value 1", "Value 2"], view.Table!.Headers);
        Assert.Equal(["A1", "Hidden", "not set", "5", "6"], Assert.Single(view.Table.Rows));
    }

    [Fact]
    public void One_value_with_a_shape_is_a_text()
    {
        CosemValueView view = CosemValueFormatter.Format(1, 2, "<Hidden />", Localizer, new CosemScalar("visible-string", Secret: true));

        Assert.Equal(("Hidden", null), (view.Text, view.Table));
        Assert.Equal("Hidden", CosemValueFormatter.Format(1, 2, "<Hidden />", Localizer).Text);
        Assert.Equal("cmnet", CosemValueFormatter.Format(1, 2, """<String Value="cmnet" />""", Localizer, new CosemScalar("visible-string")).Text);
    }

    [Fact]
    public void An_answer_that_does_not_fit_its_shape_shows_as_today()
        => Assert.Equal(Value(1, 2, """<UInt32 Value="0000002A" />"""), CosemValueFormatter.Format(1, 2, """<UInt32 Value="0000002A" />""", Localizer, new CosemList(new CosemScalar("enum"))));

    // Only an answer stored by an older release can have one.
    [Fact]
    public void A_secret_in_a_stored_answer_is_not_shown()
    {
        string open = Point.Replace("<Hidden />", """<OctetString Value="533363726574" />""", StringComparison.Ordinal);

        CosemValueView fits = CosemValueFormatter.Format(1, 2, open, Localizer, points);
        CosemValueView odd = CosemValueFormatter.Format(1, 2, """<OctetString Value="533363726574" />""", Localizer, points);

        Assert.DoesNotContain("533363726574", fits.RawXml, StringComparison.Ordinal);
        Assert.Equal("Hidden", fits.Table!.Rows[0][1]);
        Assert.Equal(new CosemValueView("Hidden", null, string.Empty), odd);
    }

    [Fact]
    public void Malformed_xml_falls_back_to_raw()
    {
        CosemValueView view = Value(3, 2, "<UInt32 Value=");

        Assert.Equal("<UInt32 Value=", view.Text);
        Assert.Null(view.Table);
        Assert.Equal("<UInt32 Value=", view.RawXml);
    }

    [Fact]
    public void Scaled_applies_positive_and_negative_scalers_and_bounds_large_ones()
    {
        static string Su(string scaler) => $"""<Structure Qty="02"><Int8 Value="{scaler}" /><Enum Value="1E" /></Structure>""";

        Assert.Equal("500 Wh", CosemValueFormatter.Scaled("""<UInt8 Value="05" />""", Su("02"), Localizer));
        Assert.Equal("-12.3 Wh", CosemValueFormatter.Scaled("""<Int32 Value="FFFFFF85" />""", Su("FF"), Localizer));
        Assert.Null(CosemValueFormatter.Scaled("""<UInt8 Value="05" />""", Su("64"), Localizer));
        Assert.Null(CosemValueFormatter.Scaled("""<UInt32 Value="FFFFFFFF" />""", Su("1C"), Localizer));
    }

    [Fact]
    public void Scaler_and_unit_outside_int_range_do_not_read()
    {
        const string Huge = """<Structure Qty="02"><UInt64 Value="FFFFFFFFFFFFFFFF" /><Enum Value="1E" /></Structure>""";

        Assert.Null(CosemValueFormatter.Scaled("""<UInt8 Value="05" />""", Huge, Localizer));
        Assert.StartsWith("{18446744073709551615", Value(3, 3, Huge).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Unsigned_64_is_not_shown_negative_and_wrong_width_is_raw()
    {
        Assert.Equal("18446744073709551615", Value(1, 2, """<UInt64 Value="FFFFFFFFFFFFFFFF" />""").Text);
        Assert.Equal("""<UInt16 Value="01" />""", Value(1, 2, """<UInt16 Value="01" />""").Text);
    }

    [Fact]
    public void Clock_attribute_2_shows_clock_text()
    {
        string xml = Clock(new CosemDateTime(new DateTime(2026, 12, 13, 10, 42, 2, DateTimeKind.Unspecified), 0, 0x00));

        Assert.StartsWith("2026-12-13 10:42:02", Value(8, 2, xml).Text, StringComparison.Ordinal);
    }

    private static readonly IStringLocalizer Localizer = new Defaults();

    private static CosemValueView Value(ushort classId, byte index, string xml) =>
        CosemValueFormatter.Format(classId, index, xml, Localizer);

    private sealed class Defaults : IStringLocalizer
    {
        public LocalizedString this[string name] => new(name, name, resourceNotFound: true);

        public LocalizedString this[string name, params object[] arguments] => this[name];

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private static string Clock(CosemDateTime value) => CosemData.OctetString(value.ToBytes());
}
