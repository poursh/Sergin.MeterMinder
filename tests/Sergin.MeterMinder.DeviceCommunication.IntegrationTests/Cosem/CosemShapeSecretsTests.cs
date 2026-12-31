using ErrorOr;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Cosem;

/// <summary>The secrets of an answer replaced by a marker, by its shape.</summary>
public sealed class CosemShapeSecretsTests
{
    private const string Hidden = "<Hidden />";

    public static TheoryData<string, string> Rows => new()
    {
        { CosemTestShapes.Row(0, "<Array Qty=\"00\" />"), CosemTestShapes.Row(0, "<Array Qty=\"00\" />") },
        { CosemTestShapes.Row(0, "<None />"), CosemTestShapes.Row(0, "<None />") },
        { CosemTestShapes.Row(0, "<OctetString Value=\"\" />"), CosemTestShapes.Row(0, "<OctetString Value=\"\" />") },
        { CosemTestShapes.Row(1, CosemTestShapes.Octets("5333637265745333")), CosemTestShapes.Row(1, Hidden) },
        { CosemTestShapes.Row(1, CosemTestShapes.Octets("")), CosemTestShapes.Row(1, Hidden) },
        { CosemTestShapes.Row(1, Hidden), CosemTestShapes.Row(1, Hidden) },
        { CosemTestShapes.Row(1, "<String Value=\"S3cretS3cret\" />"), CosemTestShapes.Row(1, Hidden) },
        { CosemTestShapes.Row(1, "<None />"), CosemTestShapes.Row(1, Hidden) },
        {
            CosemTestShapes.Row(2, CosemTestShapes.Array(CosemTestShapes.KeyItem(3, ""), CosemTestShapes.KeyItem(0, CosemTestShapes.Key))),
            CosemTestShapes.Row(2, CosemTestShapes.Array(
                $"<Structure Qty=\"02\"><Enum Value=\"03\" />{Hidden}</Structure>", $"<Structure Qty=\"02\"><Enum Value=\"00\" />{Hidden}</Structure>"))
        },
    };

    public static TheoryData<string> OtherShapes =>
    [
        CosemTestShapes.Octets("3137"),
        CosemTestShapes.Array(CosemTestShapes.Octets("3137")),
        CosemTestShapes.Array(CosemTestShapes.Row(1, CosemTestShapes.Octets("3137") + CosemTestShapes.Octets("3137") + CosemTestShapes.Octets("3137"))),
        CosemTestShapes.Array(CosemTestShapes.Row(7, CosemTestShapes.Octets("3137"))),
        CosemTestShapes.Array(CosemTestShapes.Row(0, CosemTestShapes.Octets("3137"))),
        CosemTestShapes.Array(CosemTestShapes.Row(1, "<Structure Qty=\"01\"><String Value=\"S3cretS3cret\" /></Structure>")),
        CosemTestShapes.Array(CosemTestShapes.Row(2, CosemTestShapes.Array(CosemTestShapes.KeyItem(9, CosemTestShapes.Key)))),
        CosemTestShapes.Array(CosemTestShapes.Row(2, CosemTestShapes.Octets(CosemTestShapes.Key))),
        CosemTestShapes.Array(CosemTestShapes.Row(1, CosemTestShapes.Octets("3137"))) + "<None />",
        "<Array Qty=\"01\"><!-- S3cretS3cret --></Array>",
        "<Array Qty=\"00\">S3cretS3cret</Array>",
        "<Array Qty=\"00\" Note=\"S3cretS3cret\" />",
        "<!DOCTYPE a [<!ENTITY b \"c\">]><Array Qty=\"00\" />",
        "<Array Qty=\"01\">",
        "",
    ];

    [Theory]
    [MemberData(nameof(Rows))]
    public void Hide_replaces_every_secret_and_nothing_else(string row, string expected)
    {
        ErrorOr<string> shown = CosemShapeSecrets.Hide(CosemTestShapes.Meters, CosemTestShapes.Array(row));

        Assert.False(shown.IsError, shown.IsError ? shown.FirstError.Description : null);
        Assert.Equal(CosemTestShapes.Array(expected), shown.Value);
    }

    [Theory]
    [MemberData(nameof(OtherShapes))]
    public void Hide_refuses_an_answer_of_another_shape(string xml)
    {
        ErrorOr<string> shown = CosemShapeSecrets.Hide(CosemTestShapes.Meters, xml);

        Assert.True(shown.IsError);
        Assert.DoesNotContain(CosemTestShapes.Password, shown.FirstError.Description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_secret_alone_is_hidden_in_any_type_of_one_value()
    {
        var password = new CosemScalar("visible-string", Secret: true);

        Assert.Equal(Hidden, CosemShapeSecrets.Hide(password, "<String Value=\"S3cretS3cret\" />").Value);
        Assert.Equal(Hidden, CosemShapeSecrets.Hide(password, "<OctetString Value=\"5333637265745333\" />").Value);
        Assert.Equal(Hidden, CosemShapeSecrets.Hide(password, "<None />").Value);
        Assert.True(CosemShapeSecrets.Hide(password, "<Structure Qty=\"01\"><String Value=\"S3cretS3cret\" /></Structure>").IsError);
    }

    [Fact]
    public void Has_finds_a_secret_at_any_depth()
    {
        Assert.True(CosemShapeSecrets.Has(CosemTestShapes.Meters));
        Assert.False(CosemShapeSecrets.Has(new CosemList(new CosemStructure([new("a", "a", new CosemScalar("enum")), new("b", "b", new CosemOpen())]))));
        Assert.False(CosemShapeSecrets.Has(new CosemNull()));
    }
}
