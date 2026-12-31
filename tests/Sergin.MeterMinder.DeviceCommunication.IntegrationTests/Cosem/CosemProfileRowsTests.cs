using System.Globalization;
using System.Xml.Linq;
using Sergin.Dlms.Protocols.Wrapper;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Cosem;

/// <summary>
/// A meter may leave out a cell that follows from the row before (Blue Book, Profile generic): a time that is one capture period
/// later, or a value that did not change.
/// </summary>
public sealed class CosemProfileRowsTests
{
    private const string None = "<None />";

    private static readonly DateTime start = new(2026, 12, 13, 23, 30, 0, DateTimeKind.Unspecified);

    private static readonly CosemProfileLayout quarterHours = new([true, false], 900);

    [Fact]
    public void ATimeLeftOut_IsOnePeriodAfterTheOneBefore()
    {
        CosemProfileRows rows = Rebuild(quarterHours, [Time(0), Number(1)], [None, Number(2)], [None, Number(3)]);

        Assert.Equal([Time(0), Time(15), Time(30)], Column(rows, 0));
        Assert.Equal((2, 0), (rows.Filled, rows.TimesWithoutLayout));
    }

    [Fact]
    public void ATimeLeftOut_FollowsTheLastTimeTheMeterSent()
    {
        CosemProfileRows rows = Rebuild(quarterHours, [Time(0), Number(1)], [Time(60), Number(2)], [None, Number(3)]);

        Assert.Equal([Time(0), Time(60), Time(75)], Column(rows, 0));
    }

    [Fact]
    public void ARebuiltTime_KeepsTheDeviationAndStatus()
    {
        string first = Clock(new CosemDateTime(start, -210, 0x80));

        CosemProfileRows rows = Rebuild(quarterHours, [first, Number(1)], [None, Number(2)]);

        Assert.Equal(Clock(new CosemDateTime(start.AddMinutes(15), -210, 0x80)), Column(rows, 0)[1]);
    }

    [Fact]
    public void AValueLeftOut_IsTheOneBefore()
    {
        CosemProfileRows rows = Rebuild(quarterHours, [Time(0), Number(7)], [Time(15), None], [Time(30), None], [Time(45), Number(9)]);

        Assert.Equal([Number(7), Number(7), Number(7), Number(9)], Column(rows, 1));
        Assert.Equal(2, rows.Filled);
    }

    // The time of a maximum, for example: it repeats, it does not advance.
    [Fact]
    public void ATimeThatIsNotTheClocks_IsRepeated()
    {
        CosemProfileRows rows = Rebuild(quarterHours, [Time(0), Time(-600)], [None, None]);

        Assert.Equal([Time(-600), Time(-600)], Column(rows, 1));
    }

    [Fact]
    public void ACellLeftOutOfTheFirstRow_StaysOut_UntilTheMeterSendsOne()
    {
        CosemProfileRows rows = Rebuild(quarterHours, [None, None], [None, Number(2)], [Time(30), None]);

        Assert.Equal([None, None, Time(30)], Column(rows, 0));
        Assert.Equal([None, Number(2), Number(2)], Column(rows, 1));
        Assert.Equal((1, 0), (rows.Filled, rows.TimesWithoutLayout));
    }

    // Without the layout a time could be the clock's (it advances) or a captured one (it repeats): no guess.
    [Fact]
    public void WithoutTheLayout_ValuesAreFilledIn_AndTimesAreNot()
    {
        CosemProfileRows rows = Rebuild(null, [Time(0), Number(7)], [None, None], [None, None]);

        Assert.Equal([Time(0), None, None], Column(rows, 0));
        Assert.Equal([Number(7), Number(7), Number(7)], Column(rows, 1));
        Assert.Equal((2, 2), (rows.Filled, rows.TimesWithoutLayout));
    }

    [Fact]
    public void WithoutThePeriod_TheClockIsNotFilledIn()
    {
        CosemProfileRows rows = Rebuild(quarterHours with { CapturePeriodSeconds = null }, [Time(0), Time(-600)], [None, None]);

        Assert.Equal([Time(0), None], Column(rows, 0));
        Assert.Equal([Time(-600), Time(-600)], Column(rows, 1));
        Assert.Equal((1, 1), (rows.Filled, rows.TimesWithoutLayout));
    }

    // An event log's rows have no period: reading more attributes cannot help.
    [Fact]
    public void WithAPeriodOfZero_TheClockIsNotFilledIn()
    {
        CosemProfileRows rows = Rebuild(quarterHours with { CapturePeriodSeconds = 0 }, [Time(0), Number(1)], [None, Number(2)]);

        Assert.Equal([Time(0), None], Column(rows, 0));
        Assert.Equal((0, 0), (rows.Filled, rows.TimesWithoutLayout));
    }

    // The columns were changed since capture_objects was read.
    [Fact]
    public void ALayoutWithOtherColumns_IsNotUsed()
    {
        CosemProfileRows rows = Rebuild(new([true, false, false], 900), [Time(0), Number(7)], [None, None]);

        Assert.Equal([Time(0), None], Column(rows, 0));
        Assert.Equal((1, 1), (rows.Filled, rows.TimesWithoutLayout));
    }

    [Fact]
    public void ATimePastTheCalendar_IsNotFilledIn()
    {
        string last = Clock(new CosemDateTime(new DateTime(9999, 12, 31, 23, 59, 0, DateTimeKind.Unspecified), null, 0));

        Assert.Equal([last, None], Column(Rebuild(quarterHours, [last, Number(1)], [None, Number(2)]), 0));
    }

    [Fact]
    public void WhatTheMeterSent_IsNotChanged()
    {
        XElement sent = Buffer([Time(0), Number(1)], [None, None]);
        string before = sent.ToString();

        CosemProfileRows.Rebuild(sent, quarterHours);

        Assert.Equal(before, sent.ToString());
    }

    [Theory]
    [InlineData("""<UInt32 Value="00000001" />""")]
    [InlineData("""<Array Qty="02"><UInt8 Value="01" /><None /></Array>""")]
    [InlineData("""<Array Qty="00" />""")]
    public void WhatIsNotAListOfRows_IsLeftAlone(string xml)
        => Assert.Equal(XElement.Parse(xml).ToString(), CosemProfileRows.Rebuild(XElement.Parse(xml), quarterHours).Buffer.ToString());

    // What the DLMS library makes of null-data (0x00) in a Get response: one row of null-data and a number.
    [Fact]
    public void NullDataFromTheWire_IsACellLeftOut()
    {
        byte[] apdu = [0xC4, 0x01, 0xC1, 0x00, 0x01, 0x01, 0x02, 0x02, 0x00, 0x06, 0x00, 0x00, 0x00, 0x07];
        byte[] frame = [0x00, 0x01, 0x00, 0x01, 0x00, 0x01, 0x00, (byte)apdu.Length, .. apdu];

        XElement row = XElement.Parse(new WrapperMessage(frame).XmlPdu).Descendants("Structure").Single();

        Assert.Equal([None, Number(7)], row.Elements().Select(cell => cell.ToString()));
    }

    [Fact]
    public void TheLayout_IsReadFromTheTwoAttributes()
    {
        string objects = Array(CaptureObject(8, "0000010000FF", 2), CaptureObject(3, "0100010800FF", 2), CaptureObject(8, "0000010000FF", 3));

        var layout = CosemProfileLayout.Read(objects, """<UInt32 Value="00000384" />""");

        Assert.NotNull(layout);
        Assert.Equal([true, false, false], layout.ClockColumns);
        Assert.Equal(900u, layout.CapturePeriodSeconds);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""<UInt32 Value="384" />""")]
    [InlineData("""<None />""")]
    public void APeriodThatDoesNotRead_IsNotKnown(string? period)
        => Assert.Equal(new uint?(), CosemProfileLayout.Read(Array(CaptureObject(8, "0000010000FF", 2)), period)!.CapturePeriodSeconds);

    [Theory]
    [InlineData(null)]
    [InlineData("<Array")]
    [InlineData("""<Array Qty="00" />""")]
    [InlineData("""<Array Qty="01"><Structure Qty="01"><UInt16 Value="0008" /></Structure></Array>""")]
    public void CaptureObjectsThatDoNotRead_GiveNoLayout(string? objects)
        => Assert.Null(CosemProfileLayout.Read(objects, """<UInt32 Value="00000384" />"""));

    private static CosemProfileRows Rebuild(CosemProfileLayout? layout, params string[][] rows) => CosemProfileRows.Rebuild(Buffer(rows), layout);

    private static XElement Buffer(params string[][] rows)
        => XElement.Parse(Array([.. rows.Select(cells => $"<Structure Qty=\"{cells.Length:X2}\">{string.Concat(cells)}</Structure>")]));

    private static string Array(params string[] items) => $"<Array Qty=\"{items.Length:X2}\">{string.Concat(items)}</Array>";

    private static string CaptureObject(ushort classId, string obisHex, byte attribute)
        => $"""<Structure Qty="04"><UInt16 Value="{classId:X4}" /><OctetString Value="{obisHex}" /><Int8 Value="{attribute:X2}" /><UInt16 Value="0000" /></Structure>""";

    private static string[] Column(CosemProfileRows rows, int column)
        => [.. rows.Buffer.Elements().Select(row => row.Elements().ElementAt(column).ToString())];

    private static string Time(int minutes) => Clock(new CosemDateTime(start.AddMinutes(minutes), null, 0x00));

    private static string Clock(CosemDateTime value) => CosemData.OctetString(value.ToBytes());

    private static string Number(uint value) => string.Create(CultureInfo.InvariantCulture, $"<UInt32 Value=\"{value:X8}\" />");
}
