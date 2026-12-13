using Sergin.MeterMinder.Connector.Application.Contracts.Cosem;
using Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// The page's reading of a meter's answer, from the bare data element the Connector stores: the clock as the meter reports it
/// (with the UTC time only when the deviation is specified), and the disconnect control's output and control states. No database.
/// </summary>
public sealed class CosemResultFormatterTests
{
    private const string ClockGet = "clock.time.get";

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

    private static string Clock(CosemDateTime value) => CosemData.OctetString(value.ToBytes());
}
