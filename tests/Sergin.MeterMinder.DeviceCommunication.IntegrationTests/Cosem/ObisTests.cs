using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Cosem;

public sealed class ObisTests
{
    [Theory]
    [InlineData("0-0:1.0.0.255")]
    [InlineData("0-0:1.0.0*255")]
    [InlineData("0.0.1.0.0.255")]
    public void Obis_parses_both_forms(string text)
    {
        Assert.Equal([0, 0, 1, 0, 0, 255], Obis.Parse(text).Value);
    }

    [Theory]
    [InlineData("0-0:1.0.0.256")]
    [InlineData("0-0:1.0.0")]
    [InlineData("0.0.1.0.0")]
    [InlineData("")]
    [InlineData("a-b:c.d.e.f")]
    public void Obis_refuses_group_256_and_five_groups(string text)
    {
        Assert.True(Obis.Parse(text).IsError);
    }

    [Fact]
    public void Obis_formats_as_a_b_colon_c_d_e_f()
    {
        Assert.Equal("1-0:1.8.0.255", Obis.Format([1, 0, 1, 8, 0, 255]));
    }
}
