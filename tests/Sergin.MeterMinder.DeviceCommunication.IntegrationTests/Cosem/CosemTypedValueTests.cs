using ErrorOr;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Cosem;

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

    // A leading '+' is accepted for every numeric type ("+5" is 5); anything else non-numeric, and an empty text, is refused.
    [Theory]
    [InlineData("integer", "-1", "<Int8 Value=\"FF\" />")]
    [InlineData("integer", "-128", "<Int8 Value=\"80\" />")]
    [InlineData("integer", "127", "<Int8 Value=\"7F\" />")]
    [InlineData("long", "32767", "<Int16 Value=\"7FFF\" />")]
    [InlineData("double-long", "-1", "<Int32 Value=\"FFFFFFFF\" />")]
    [InlineData("unsigned", "255", "<UInt8 Value=\"FF\" />")]
    [InlineData("enum", "3", "<Enum Value=\"03\" />")]
    [InlineData("integer", "+5", "<Int8 Value=\"05\" />")]
    [InlineData("unsigned", "+5", "<UInt8 Value=\"05\" />")]
    public void Valid_text_converts(string dataType, string text, string expected)
        => Assert.Equal(expected, CosemTypedValue.ToXml(dataType, text).Value);

    [Theory]
    [InlineData("integer", "-129")]
    [InlineData("integer", "128")]
    [InlineData("long", "32768")]
    [InlineData("unsigned", "256")]
    [InlineData("long-unsigned", "-1")]
    [InlineData("long", "abc")]
    [InlineData("long", "")]
    [InlineData("boolean", "abc")]
    public void Invalid_text_is_format_error(string dataType, string text)
    {
        ErrorOr<string> result = CosemTypedValue.ToXml(dataType, text);

        Assert.True(result.IsError);
        Assert.Equal("Cosem.Value.Format", result.FirstError.Code);
    }
}
