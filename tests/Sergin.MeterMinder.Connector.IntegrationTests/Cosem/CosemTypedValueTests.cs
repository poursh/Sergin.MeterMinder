using ErrorOr;
using Sergin.MeterMinder.Connector.Application.Contracts.Cosem;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Cosem;

public sealed class CosemTypedValueTests
{
    [Fact]
    public void Long_minus_210_is_Int16_FF2E()
        => Assert.Equal("<Int16 Value=\"FF2E\" />", CosemTypedValue.ToXml("long", "-210").Value);

    [Fact]
    public void Long_unsigned_900_is_UInt16_0384()
        => Assert.Equal("<UInt16 Value=\"0384\" />", CosemTypedValue.ToXml("long-unsigned", "900").Value);

    [Fact]
    public void Boolean_true_is_01()
        => Assert.Equal("<Boolean Value=\"01\" />", CosemTypedValue.ToXml("boolean", "true").Value);

    [Fact]
    public void Out_of_range_is_format_error()
    {
        ErrorOr<string> result = CosemTypedValue.ToXml("integer", "200");

        Assert.True(result.IsError);
        Assert.Equal("Cosem.Value.Format", result.FirstError.Code);
    }

    [Fact]
    public void Octet_string_is_unsupported()
    {
        ErrorOr<string> result = CosemTypedValue.ToXml("octet-string", "00");

        Assert.True(result.IsError);
        Assert.Equal("Cosem.Value.Unsupported", result.FirstError.Code);
    }
}
