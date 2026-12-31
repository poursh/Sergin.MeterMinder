using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Cosem;

public sealed class CosemDateTimeTests
{
    [Fact]
    public void Hes_time_now_encodes_utc_deviation_zero()
    {
        var value = CosemDateTime.UtcNow(new DateTime(2026, 12, 13, 10, 42, 3, DateTimeKind.Utc));

        Assert.Equal("07EA0C0D070A2A0300000000", Convert.ToHexString(value.ToBytes()));
    }

    [Fact]
    public void Deviation_minus_210_round_trips()
    {
        var value = new CosemDateTime(new DateTime(2026, 12, 13, 14, 12, 3, DateTimeKind.Unspecified), -210, 0);

        byte[] bytes = value.ToBytes();

        Assert.Equal("FF2E", Convert.ToHexString(bytes.AsSpan(9, 2)));
        CosemDateTime back = CosemDateTime.FromBytes(bytes).Value;
        Assert.Equal(value, back);
        Assert.Equal(new DateTime(2026, 12, 13, 10, 42, 3, DateTimeKind.Utc), back.ToUtc());
        Assert.Equal(DateTimeKind.Utc, back.ToUtc()!.Value.Kind);
    }

    [Fact]
    public void Not_specified_deviation_is_8000_and_has_no_utc()
    {
        var value = new CosemDateTime(new DateTime(2026, 12, 13, 10, 42, 3, DateTimeKind.Unspecified), null, 0);

        byte[] bytes = value.ToBytes();

        Assert.Equal("8000", Convert.ToHexString(bytes.AsSpan(9, 2)));
        CosemDateTime back = CosemDateTime.FromBytes(bytes).Value;
        Assert.Null(back.DeviationMinutes);
        Assert.Null(back.ToUtc());
    }

    [Fact]
    public void Day_of_week_on_2028_02_29_is_tuesday()
    {
        byte[] bytes = new CosemDateTime(new DateTime(2028, 2, 29, 0, 0, 0, DateTimeKind.Unspecified), 0, 0).ToBytes();

        Assert.Equal(2, bytes[4]);
    }

    [Fact]
    public void Year_end_round_trips()
    {
        var value = new CosemDateTime(new DateTime(2026, 12, 31, 23, 59, 59, DateTimeKind.Unspecified), 0, 0);

        Assert.Equal(value, CosemDateTime.FromBytes(value.ToBytes()).Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    [InlineData(13)]
    public void FromBytes_refuses_wrong_length(int length)
    {
        Assert.True(CosemDateTime.FromBytes(new byte[length]).IsError);
    }

    [Fact]
    public void FromBytes_refuses_an_unspecified_date()
    {
        byte[] bytes = Convert.FromHexString("FFFF0C0D070A2A0300000000");

        Assert.True(CosemDateTime.FromBytes(bytes).IsError);
    }

    [Fact]
    public void FromBytes_reads_a_meter_clock_with_unspecified_weekday_and_hundredths()
    {
        CosemDateTime value = CosemDateTime.FromBytes(Convert.FromHexString("07EA0C0DFF0D371D58000000")).Value;

        Assert.Equal(new DateTime(2026, 12, 13, 13, 55, 29, 880, DateTimeKind.Unspecified), value.DateTime);
        Assert.Equal((short)0, value.DeviationMinutes);
    }

    [Theory]
    [InlineData((short)841)]
    [InlineData((short)-721)]
    public void A_deviation_outside_minus_720_to_840_is_refused(short deviation)
    {
        var value = new CosemDateTime(new DateTime(2026, 12, 13, 10, 42, 3, DateTimeKind.Unspecified), deviation, 0);
        byte[] bytes = Convert.FromHexString("07EA0C0D070A2A0300000000");
        System.Buffers.Binary.BinaryPrimitives.WriteInt16BigEndian(bytes.AsSpan(9), deviation);

        Assert.Throws<ArgumentOutOfRangeException>(value.ToBytes);
        Assert.True(CosemDateTime.FromBytes(bytes).IsError);
    }

    [Theory]
    [InlineData((short)840)]
    [InlineData((short)-720)]
    public void The_deviation_limits_are_accepted(short deviation)
    {
        var value = new CosemDateTime(new DateTime(2026, 12, 13, 10, 42, 3, DateTimeKind.Unspecified), deviation, 0);

        Assert.Equal(value, CosemDateTime.FromBytes(value.ToBytes()).Value);
    }

    // Sunday 2026-12-13 10:20:30 UTC is 13:50:30 in Tehran.
    [Fact]
    public void Local_time_has_no_deviation_and_no_status()
    {
        var utc = new DateTime(2026, 12, 13, 10, 20, 30, DateTimeKind.Utc);

        Assert.Equal(
            "07EA0C0D070D321E008000FF",
            Convert.ToHexString(CosemDateTime.LocalAt(utc, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")).ToBytes()));
    }

    // The day of week is that of the local date.
    [Fact]
    public void Local_time_after_midnight_is_the_next_day()
    {
        var utc = new DateTime(2026, 12, 13, 22, 0, 0, DateTimeKind.Unspecified);

        Assert.Equal(
            "07EA0C0E01011E00008000FF",
            Convert.ToHexString(CosemDateTime.LocalAt(utc, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")).ToBytes()));
    }
}
