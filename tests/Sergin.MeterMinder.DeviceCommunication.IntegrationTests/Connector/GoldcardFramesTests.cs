using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Connector;

/// <summary>The Connector's own reading of the frames a Goldcard DCU sends unasked, against the bytes of the vendor document.</summary>
public class GoldcardFramesTests
{
    private const string Number = "GCED90000005";
    private const string Login = "00010001000100120A010C4743454439303030303030350011098ECF";
    private const string Heartbeat = "00010001000100120C010C4743454439303030303030351109DE05";
    private const string Push =
        "00010001000100480F4000000100020209060100630100FF010102031400000000000001D80A0C3137353830303030363432310205090C07E6080F01130F00FFFFC4001180120000060000000012093A";

    // A login up to its number: the number's length and the number follow.
    private const string LoginStart = "00010001000100120A01";

    [Theory]
    [InlineData(Login, nameof(GoldcardFrameKind.Login))]
    [InlineData(Heartbeat, nameof(GoldcardFrameKind.Heartbeat))]
    public void Vendor_login_and_heartbeat_are_read(string hex, string expected)
    {
        byte[] frame = Convert.FromHexString(hex);

        Assert.True(GoldcardFrames.IsUnsolicited(frame));
        Assert.True(GoldcardFrames.TryRead(frame, out GoldcardFrameKind kind, out string number, out byte? signal));
        Assert.Equal((expected, Number, (byte?)9), (kind.ToString(), number, signal));
    }

    // What the reader hands over: it goes by the length in the header, which is too short.
    [Theory]
    [InlineData(Login)]
    [InlineData(Heartbeat)]
    public void Login_cut_after_the_declared_18_bytes_is_read(string hex)
    {
        Assert.True(GoldcardFrames.TryRead(Convert.FromHexString(hex)[..(8 + 18)], out _, out string number, out byte? signal));
        Assert.Equal((Number, (byte?)9), (number, signal));
    }

    [Fact]
    public void Login_that_ends_with_its_number_has_no_signal()
    {
        Assert.True(GoldcardFrames.TryRead(Convert.FromHexString(Login)[..(8 + 3 + Number.Length)], out _, out string number, out byte? signal));
        Assert.Equal((Number, (byte?)null), (number, signal));
    }

    [Fact]
    public void Push_is_told_without_its_content()
    {
        byte[] frame = Convert.FromHexString(Push);

        Assert.True(GoldcardFrames.IsUnsolicited(frame));
        Assert.True(GoldcardFrames.TryRead(frame, out GoldcardFrameKind kind, out string number, out byte? signal));
        Assert.Equal((GoldcardFrameKind.Push, string.Empty, (byte?)null), (kind, number, signal));
    }

    [Fact]
    public void Answers_match_the_table()
    {
        Assert.Equal("0001000100010012AA030C474345443930303030303035000000", Convert.ToHexString(GoldcardFrames.LoginAnswer(Number)));
        Assert.Equal("0001000100010011CC030C4743454439303030303030350000", Convert.ToHexString(GoldcardFrames.HeartbeatAnswer(Number)));
    }

    [Theory]
    [InlineData("0D474345443930303030303035")]
    [InlineData("FF474345443930303030303035")]
    [InlineData("")]
    public void Number_length_beyond_the_frame_is_refused(string rest)
        => Assert.False(GoldcardFrames.TryRead(Convert.FromHexString(LoginStart + rest), out _, out _, out _));

    [Theory]
    [InlineData("000011098ECF")]
    [InlineData("1147434544393030303030303530303030300011098ECF")]
    public void Empty_and_17_character_numbers_are_refused(string rest)
        => Assert.False(GoldcardFrames.TryRead(Convert.FromHexString(LoginStart + rest), out _, out _, out _));

    // The number is looked up and logged, so nothing but printable characters gets that far.
    [Theory]
    [InlineData("0347430A0011098ECF")]
    [InlineData("034743FF0011098ECF")]
    public void Number_with_other_than_printable_characters_is_refused(string rest)
        => Assert.False(GoldcardFrames.TryRead(Convert.FromHexString(LoginStart + rest), out _, out _, out _));

    [Theory]
    [InlineData("0001000100010012C4014F00090C07E70311050A2A06008000FF")]
    [InlineData("0001000100010021E7000C313735383030303036343231C4014B00090C07E6080F01131016FFFFC400")]
    [InlineData("0001000100010000")]
    public void Get_response_and_prefixed_answer_are_not_unsolicited(string hex)
    {
        byte[] frame = Convert.FromHexString(hex);

        Assert.False(GoldcardFrames.IsUnsolicited(frame));
        Assert.False(GoldcardFrames.TryRead(frame, out _, out _, out _));
    }
}
