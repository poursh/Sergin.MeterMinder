using Gurux.DLMS;
using Gurux.DLMS.Enums;
using Sergin.MeterMinder.Connector.Application.Contracts.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.Connector.Infrastructure.CosemRequests;
using Sergin.MeterMinder.Connector.Infrastructure.Dlms;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Connector;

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
        var work = new CosemWork(Guid.CreateVersion7(), "M", CosemOperation.Get, 1, "0-0:96.1.0.255", 2, null);

        Assert.Equal("C001C100010000600100FF0200", Encode(CosemRequestSender.BuildRequest(work, SentAt)));
    }

    // Sunday 2026-12-13 10:20:30 UTC: day of week 7, hundredths 00, deviation 0, clock status 00.
    [Fact]
    public void Set_to_hes_time_sends_the_utc_time_at_send()
    {
        var work = new CosemWork(Guid.CreateVersion7(), "M", CosemOperation.Set, 8, "0-0:1.0.0.255", 2, CosemData.HesTimeNowMarker);

        Assert.Equal(
            "C101C100080000010000FF0200090C07EA0C0D070A141E00000000",
            Encode(CosemRequestSender.BuildRequest(work, SentAt)));
    }

    [Fact]
    public void Set_sends_the_value_as_given()
    {
        var work = new CosemWork(
            Guid.CreateVersion7(), "M", CosemOperation.Set, 8, "0-0:1.0.0.255", 2, """<OctetString Value="07E9060F070C1E00008000FF" />""");

        Assert.Equal(
            "C101C100080000010000FF0200090C07E9060F070C1E00008000FF",
            Encode(CosemRequestSender.BuildRequest(work, SentAt)));
    }

    // The disconnect control methods take integer 0.
    [Fact]
    public void Action_sends_its_parameter()
    {
        var work = new CosemWork(Guid.CreateVersion7(), "M", CosemOperation.Action, 70, "0-0:96.3.10.255", 1, CosemData.Integer(0));

        Assert.Equal("C301C10046000060030AFF01010F00", Encode(CosemRequestSender.BuildRequest(work, SentAt)));
    }

    private static string Encode(string xml)
        => Convert.ToHexString(new GXDLMSTranslator(TranslatorOutputType.SimpleXml) { Hex = true }.XmlToPdu(xml));
}
