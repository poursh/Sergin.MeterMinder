using Gurux.DLMS;
using Gurux.DLMS.Enums;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Connector;

/// <summary>
/// The request XML the worker sends, checked by encoding it with the Gurux translator the simulator's meters decode with.
/// The simulator answers no Set or Action yet, so these pin the wire bytes instead.
/// </summary>
public class CosemRequestSenderTests
{
    private static readonly DateTime SentAt = new(2026, 12, 13, 10, 20, 30, DateTimeKind.Utc);

    [Fact]
    public void Get_names_the_attribute()
    {
        var work = new CosemWork(Guid.CreateVersion7(), Guid.CreateVersion7(), "M", CosemOperation.Get, 1, "0-0:96.1.0.255", 2, null);

        Assert.Equal("C001C100010000600100FF0200", Encode(CosemRequestSender.BuildRequest(work, SentAt)));
    }

    [Fact]
    public void Build_request_get_with_selection_adds_access_selection()
    {
        (byte selector, string parameters) = CosemAccessSelection.Build(CosemSelection.ByEntry(95, 96));
        var work = new CosemWork(Guid.CreateVersion7(), Guid.CreateVersion7(), "M", CosemOperation.Get, 7, "1-0:99.1.0.255", 2, null, selector, parameters);

        string xml = CosemRequestSender.BuildRequest(work, SentAt);

        System.Xml.Linq.XElement normal = System.Xml.Linq.XElement.Parse(xml).Element("GetRequestNormal")!;
        Assert.Equal(
            ["InvokeIdAndPriority", "AttributeDescriptor", "AccessSelection"],
            normal.Elements().Select(e => e.Name.LocalName));

        // Access selection present (01), selector 2, then the entry structure: 95 to 96, columns 1 to 0 (all).
        Assert.Equal(
            "C001C10007010063" + "0100FF" + "0201" + "02" + "020406" + "0000005F" + "06" + "00000060" + "120001" + "120000",
            Encode(xml));
    }

    [Fact]
    public void Build_request_get_without_selection_has_none()
    {
        var work = new CosemWork(Guid.CreateVersion7(), Guid.CreateVersion7(), "M", CosemOperation.Get, 7, "1-0:99.1.0.255", 7, null);

        string xml = CosemRequestSender.BuildRequest(work, SentAt);

        System.Xml.Linq.XElement normal = System.Xml.Linq.XElement.Parse(xml).Element("GetRequestNormal")!;
        Assert.Null(normal.Element("AccessSelection"));
        Assert.Equal("C001C10007010063" + "0100FF" + "0700", Encode(xml));
    }

    // A Get may read; a selection on a write or a method call is never sent.
    [Theory]
    [InlineData(CosemOperation.Set)]
    [InlineData(CosemOperation.Action)]
    public void Build_request_with_selection_on_a_set_or_action_throws(CosemOperation operation)
    {
        (byte selector, string parameters) = CosemAccessSelection.Build(CosemSelection.ByEntry(1, 2));
        var work = new CosemWork(Guid.CreateVersion7(), Guid.CreateVersion7(), "M", operation, 7, "1-0:99.1.0.255", 2, CosemData.Integer(0), selector, parameters);

        Assert.Throws<InvalidOperationException>(() => CosemRequestSender.BuildRequest(work, SentAt));
    }

    // Sunday 2026-12-13 10:20:30 UTC: day of week 7, hundredths 00, deviation 0, clock status 00.
    [Fact]
    public void Set_to_hes_time_sends_the_utc_time_at_send()
    {
        var work = new CosemWork(Guid.CreateVersion7(), Guid.CreateVersion7(), "M", CosemOperation.Set, 8, "0-0:1.0.0.255", 2, CosemData.HesTimeNowMarker);

        Assert.Equal(
            "C101C100080000010000FF0200090C07EA0C0D070A141E00000000",
            Encode(CosemRequestSender.BuildRequest(work, SentAt)));
    }

    // The same moment in Tehran, 13:50:30: deviation 8000 and clock status FF, both "not specified".
    [Fact]
    public void Set_to_hes_time_with_a_zone_sends_local_time()
    {
        var work = new CosemWork(Guid.CreateVersion7(), Guid.CreateVersion7(), "M", CosemOperation.Set, 8, "0-0:1.0.0.255", 2, CosemData.HesTimeNowMarker);

        Assert.Equal(
            "C101C100080000010000FF0200090C07EA0C0D070D321E008000FF",
            Encode(CosemRequestSender.BuildRequest(work, SentAt, zone: TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran"))));
    }

    [Fact]
    public void Range_read_with_a_zone_sends_local_limits()
    {
        (byte selector, string parameters) = CosemAccessSelection.Build(CosemSelection.ByRange(SentAt.AddHours(-1), SentAt));
        var work = new CosemWork(Guid.CreateVersion7(), Guid.CreateVersion7(), "M", CosemOperation.Get, 7, "1-0:99.1.0.255", 2, null, selector, parameters);

        string sent = Encode(CosemRequestSender.BuildRequest(work, SentAt, zone: TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")));

        Assert.Contains("090C07EA0C0D070C321E008000FF090C07EA0C0D070D321E008000FF", sent, StringComparison.Ordinal);
    }

    [Fact]
    public void Set_sends_the_value_as_given()
    {
        var work = new CosemWork(
            Guid.CreateVersion7(), Guid.CreateVersion7(), "M", CosemOperation.Set, 8, "0-0:1.0.0.255", 2, """<OctetString Value="07E9060F070C1E00008000FF" />""");

        Assert.Equal(
            "C101C100080000010000FF0200090C07E9060F070C1E00008000FF",
            Encode(CosemRequestSender.BuildRequest(work, SentAt)));
    }

    // The disconnect control methods take integer 0.
    [Fact]
    public void Action_sends_its_parameter()
    {
        var work = new CosemWork(Guid.CreateVersion7(), Guid.CreateVersion7(), "M", CosemOperation.Action, 70, "0-0:96.3.10.255", 1, CosemData.Integer(0));

        Assert.Equal("C301C10046000060030AFF01010F00", Encode(CosemRequestSender.BuildRequest(work, SentAt)));
    }

    [Fact]
    public void Get_answered_in_two_blocks_is_one_answer()
    {
        // The data 01 02 02 11 05 02 02 11 06 (an array of two structures) split after the sixth byte.
        string[] blocks = [Block(lastBlock: false, 1, "010202110502"), Block(lastBlock: true, 2, "021106")];

        CosemSendResult result = CosemRequestSender.Interpret(CosemOperation.Get, blocks);

        Assert.True(result.Succeeded, result.Error);
        var data = System.Xml.Linq.XElement.Parse(result.ResultXml!);
        Assert.Equal("Array", data.Name.LocalName);
        Assert.Equal("02", data.Attribute("Qty")!.Value);
    }

    [Fact]
    public void Get_with_a_block_chain_that_never_ends_is_incomplete()
    {
        CosemSendResult result = CosemRequestSender.Interpret(CosemOperation.Get, [Block(lastBlock: false, 1, "0102021105"), Block(lastBlock: false, 2, "0211")]);

        Assert.False(result.Succeeded);
        Assert.Null(result.ResultCode);
        Assert.Equal("The meter's block answer was incomplete.", result.Error);
    }

    [Fact]
    public void Get_answered_in_one_block_is_joined()
    {
        CosemSendResult result = CosemRequestSender.Interpret(CosemOperation.Get, [Block(lastBlock: true, 1, "0102021105021106")]);

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal("Array", System.Xml.Linq.XElement.Parse(result.ResultXml!).Name.LocalName);
    }

    [Fact]
    public void Get_with_a_malformed_block_is_incomplete()
    {
        CosemSendResult result = CosemRequestSender.Interpret(CosemOperation.Get, ["<GetResponse><GetResponseWithDataBlock /></GetResponse>", "not xml"]);

        Assert.False(result.Succeeded);
        Assert.Equal("The meter's block answer was incomplete.", result.Error);
    }

    [Fact]
    public void Get_with_an_unreadable_single_answer_is_not_called_a_block_answer()
    {
        CosemSendResult result = CosemRequestSender.Interpret(CosemOperation.Get, ["not xml"]);

        Assert.False(result.Succeeded);
        Assert.Null(result.ResultCode);
        Assert.Equal("The meter's answer could not be read.", result.Error);
    }

    // A block that carries a data access result: the chain ends there and the refusal is the answer, not an error.
    [Fact]
    public void Get_block_chain_ending_in_a_data_access_error_is_a_refusal()
    {
        const string refusal = """
            <GetResponse>
              <GetResponseWithDataBlock>
                <InvokeIdAndPriority Value="C1" />
                <Result>
                  <LastBlock Value="01" />
                  <BlockNumber Value="00000002" />
                  <Result>
                    <DataAccessError Value="HardwareFault" />
                  </Result>
                </Result>
              </GetResponseWithDataBlock>
            </GetResponse>
            """;

        CosemSendResult result = CosemRequestSender.Interpret(CosemOperation.Get, [Block(lastBlock: false, 1, "010202110502"), refusal]);

        Assert.False(result.Succeeded);
        Assert.Null(result.Error);
        Assert.Equal("HardwareFault", result.ResultCode);
    }

    [Fact]
    public void Set_with_several_answers_is_refused()
    {
        CosemSendResult result = CosemRequestSender.Interpret(CosemOperation.Set, [Block(lastBlock: false, 1, "01"), Block(lastBlock: true, 2, "00")]);

        Assert.False(result.Succeeded);
        Assert.Contains("2 parts to a Set request", result.Error, StringComparison.Ordinal);
    }

    // Behind a gateway each request carries another invoke id, so a late answer to the one before is told apart.
    [Fact]
    public void Request_carries_the_invoke_id_it_is_given()
    {
        CosemWork read = new(Guid.CreateVersion7(), Guid.CreateVersion7(), "TST0000000000001", CosemOperation.Get, 8, "0-0:1.0.0.255", 2, null);

        Assert.Equal("C001C200080000010000FF0200", Encode(CosemRequestSender.BuildRequest(read, SentAt, "C2")));
    }

    [Theory]
    [InlineData("C2", true)]
    [InlineData("42", true)] // the priority bits are not part of the id
    [InlineData("C1", false)]
    [InlineData("CF", false)]
    public void Answer_is_the_requests_only_with_its_invoke_id(string answered, bool expected)
    {
        string answer = Block(lastBlock: true, 1, "00").Replace("\"C1\"", $"\"{answered}\"", StringComparison.Ordinal);

        Assert.Equal(expected, GatewayInvokeIds.Answers([answer], "C2"));
        Assert.Equal(expected, GatewayInvokeIds.Answers([$"<SetResponse><SetResponseNormal><InvokeIdAndPriority Value=\"{answered}\" /><Result Value=\"Success\" /></SetResponseNormal></SetResponse>"], "C2"));
        Assert.Equal(expected, GatewayInvokeIds.Answers([$"<ActionResponse><ActionResponseNormal><InvokeIdAndPriority Value=\"{answered}\" /><Result Value=\"Success\" /></ActionResponseNormal></ActionResponse>"], "C2"));
    }

    // A late block of an earlier read, in the middle of this one's.
    [Fact]
    public void Every_block_must_carry_the_requests_invoke_id()
    {
        string own = Block(lastBlock: false, 1, "00").Replace("\"C1\"", "\"C2\"", StringComparison.Ordinal);
        string late = Block(lastBlock: true, 2, "00");

        Assert.True(GatewayInvokeIds.Answers([own, own], "C2"));
        Assert.False(GatewayInvokeIds.Answers([own, late], "C2"));
    }

    private static string Block(bool lastBlock, int number, string rawHex)
        => $"""
            <GetResponse>
              <GetResponseWithDataBlock>
                <InvokeIdAndPriority Value="C1" />
                <Result>
                  <LastBlock Value="{(lastBlock ? "01" : "00")}" />
                  <BlockNumber Value="{number:X8}" />
                  <Result>
                    <RawData Value="{rawHex}" />
                  </Result>
                </Result>
              </GetResponseWithDataBlock>
            </GetResponse>
            """;

    private static string Encode(string xml)
        => Convert.ToHexString(new GXDLMSTranslator(TranslatorOutputType.SimpleXml) { Hex = true }.XmlToPdu(xml));
}
