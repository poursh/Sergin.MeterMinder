using System.Xml.Linq;
using Sergin.Dlms.Protocols.Wrapper;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Cosem;

public sealed class CosemDataTests
{
    // The Get fixtures below were captured from the simulator over a real association (GXDLMS XML as Sergin.Dlms renders it).
    private const string ClockResponse = """
        <GetResponse>
          <GetResponseNormal>
            <InvokeIdAndPriority Value="C1" />
            <Result>
              <Data>
                <OctetString Value="07EA0C0DFF0D371D58000000" />
              </Data>
            </Result>
          </GetResponseNormal>
        </GetResponse>
        """;

    private const string UndefinedObjectResponse = """
        <GetResponse>
          <GetResponseNormal>
            <InvokeIdAndPriority Value="C1" />
            <Result>
              <DataAccessError Value="UndefinedObject" />
            </Result>
          </GetResponseNormal>
        </GetResponse>
        """;

    private const string Uint32Response = """
        <GetResponse>
          <GetResponseNormal>
            <InvokeIdAndPriority Value="C1" />
            <Result>
              <Data>
                <UInt32 Value="00000000" />
              </Data>
            </Result>
          </GetResponseNormal>
        </GetResponse>
        """;

    // The library gives a visible string as its text and an octet string as hex.
    [Theory]
    [InlineData("OctetString", "56312E32", "V1.2")]
    [InlineData("String", "V1.2", "V1.2")]
    [InlineData("String", "0102", "0102")]
    public void AsciiText_reads_both_string_types(string element, string value, string expected)
        => Assert.Equal(expected, CosemData.AsciiText(element, value).Value);

    // The bytes a device sends: a wrapper header, then a Get response with a visible string (0A) or an octet string (09).
    [Theory]
    [InlineData("0A", "String")]
    [InlineData("09", "OctetString")]
    public void A_text_from_the_wire_is_read_as_the_device_wrote_it(string tag, string element)
    {
        byte[] frame = Convert.FromHexString($"000100010001000AC401C100{tag}0456312E32");

        XElement data = CosemData.Read(new WrapperMessage(frame).XmlPdu).Value.Data!;

        Assert.Equal(element, data.Name.LocalName);
        Assert.Equal("V1.2", CosemData.AsciiText(data.Name.LocalName, data.Attribute("Value")!.Value).Value);
    }

    [Fact]
    public void Octet_string_and_integer_render_the_gxdlms_elements()
    {
        Assert.Equal("""<OctetString Value="0A0B" />""", CosemData.OctetString([0x0A, 0x0B]));
        Assert.Equal("""<Int8 Value="00" />""", CosemData.Integer(0));
        Assert.Equal("""<Int8 Value="FF" />""", CosemData.Integer(-1));
    }

    [Fact]
    public void ParseSingle_accepts_one_known_element()
    {
        XElement element = CosemData.ParseSingle("""<OctetString Value="0A" />""").Value;

        Assert.Equal("OctetString", element.Name.LocalName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("""<OctetString Value="0A" /><Int8 Value="00" />""")]
    [InlineData("not xml")]
    [InlineData("<Unknown />")]
    [InlineData("""<!DOCTYPE OctetString [<!ENTITY x "y">]><OctetString Value="0A" />""")]
    public void ParseSingle_refuses_two_roots_and_garbage(string xml)
    {
        Assert.True(CosemData.ParseSingle(xml).IsError);
    }

    [Fact]
    public void Read_returns_result_code_for_data_access_error()
    {
        CosemValue value = CosemData.Read(
            """<GetResponse><GetResponseNormal><InvokeIdAndPriority Value="C1" /><Result><DataAccessError Value="ReadWriteDenied" /></Result></GetResponseNormal></GetResponse>""").Value;

        Assert.Equal("ReadWriteDenied", value.ResultCode);
        Assert.Null(value.Data);
    }

    [Fact]
    public void Read_returns_result_code_for_the_captured_undefined_object()
    {
        Assert.Equal("UndefinedObject", CosemData.Read(UndefinedObjectResponse).Value.ResultCode);
    }

    [Fact]
    public void Read_returns_data_on_success()
    {
        CosemValue value = CosemData.Read(ClockResponse).Value;

        Assert.Null(value.ResultCode);
        Assert.Equal("OctetString", value.Data!.Name.LocalName);
        Assert.Equal("07EA0C0DFF0D371D58000000", value.Data.Attribute("Value")!.Value);
        Assert.Equal("UInt32", CosemData.Read(Uint32Response).Value.Data!.Name.LocalName);
    }

    [Fact]
    public void Read_returns_the_result_of_a_set_response()
    {
        // Synthetic: Gurux element naming, not captured from a device.
        const string ok = """<SetResponse><SetResponseNormal><InvokeIdAndPriority Value="C1" /><Result Value="Success" /></SetResponseNormal></SetResponse>""";
        const string denied = """<SetResponse><SetResponseNormal><InvokeIdAndPriority Value="C1" /><Result Value="ReadWriteDenied" /></SetResponseNormal></SetResponse>""";

        Assert.Null(CosemData.Read(ok).Value.ResultCode);
        Assert.Equal("ReadWriteDenied", CosemData.Read(denied).Value.ResultCode);
    }

    [Fact]
    public void Read_returns_the_result_and_return_data_of_an_action_response()
    {
        // Synthetic: Gurux element naming, not captured from a device.
        const string ok = """<ActionResponse><ActionResponseNormal><InvokeIdAndPriority Value="C1" /><SingleResponse><Result Value="Success" /><ReturnParameters><Data><Int8 Value="00" /></Data></ReturnParameters></SingleResponse></ActionResponseNormal></ActionResponse>""";
        const string failed = """<ActionResponse><ActionResponseNormal><InvokeIdAndPriority Value="C1" /><SingleResponse><Result Value="ObjectUnavailable" /></SingleResponse></ActionResponseNormal></ActionResponse>""";

        CosemValue success = CosemData.Read(ok).Value;
        Assert.Null(success.ResultCode);
        Assert.Equal("Int8", success.Data!.Name.LocalName);
        Assert.Equal("ObjectUnavailable", CosemData.Read(failed).Value.ResultCode);
    }

    [Fact]
    public void Read_refuses_garbage_and_a_response_with_nothing_to_read()
    {
        Assert.True(CosemData.Read("not xml").IsError);
        Assert.True(CosemData.Read("<GetResponse />").IsError);
    }

    [Fact]
    public void Read_refuses_a_doctype()
    {
        Assert.True(CosemData.Read("""<!DOCTYPE GetResponse [<!ENTITY x "y">]><GetResponse />""").IsError);
    }
}
