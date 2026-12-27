using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Shapes;
using Sergin.MeterMinder.Connector.Integrations.Goldcard;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>The COSEM objects and requests of a Goldcard DCU, as its vendor document lists them.</summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class GoldcardCosemTests(SerginWebApiFactory<Program> factory)
{
    private const string Commands = "0-0:96.50.0.255";

    private static IEnumerable<CosemCatalogEntry> Own => GoldcardCosem.Catalog.Entries.Where(entry => entry.Key.StartsWith("goldcard.", StringComparison.Ordinal));

    [Theory]
    [InlineData("goldcard.apn.set", "0-0:96.50.25.255", 2, true)]
    [InlineData("goldcard.gprs-user.set", "0-0:96.50.29.255", 2, true)]
    [InlineData("goldcard.gprs-password.set", "0-0:96.50.30.255", 2, true)]
    [InlineData("goldcard.heartbeat.set", "0-0:96.50.37.255", 2, false)]
    [InlineData("goldcard.hes-address.set", "0-0:96.50.23.255", 2, true)]
    [InlineData("goldcard.hes-port.set", "0-0:96.50.24.255", 2, true)]
    [InlineData("goldcard.backup-address.set", "0-0:96.50.21.255", 2, true)]
    [InlineData("goldcard.backup-port.set", "0-0:96.50.22.255", 2, true)]
    [InlineData("goldcard.reboot", Commands, 0x8B, true)]
    public void A_command_is_the_one_the_document_describes(string key, string obis, int index, bool strong)
    {
        CosemCatalogEntry entry = Assert.IsType<CosemCatalogEntry>(GoldcardCosem.Catalog.Find(key));

        Assert.Equal((1, obis, index, strong), (entry.ClassId, entry.Obis, entry.Index, entry.Strong));
        Assert.Equal(key == "goldcard.reboot" ? CosemOperation.Action : CosemOperation.Set, entry.Operation);
    }

    [Fact]
    public void Every_command_has_an_object_a_label_and_a_confirmation() => Assert.All(Own, entry =>
    {
        CosemObjectDefinition target = Assert.IsType<CosemObjectDefinition>(GoldcardCosem.Objects.Find(entry.Obis, entry.ClassId));
        Assert.True(entry.Operation == CosemOperation.Action
            ? target.Methods!.Any(method => method.Index == entry.Index && method.HelpKey is not null)
            : target.Attributes!.Any(attribute => attribute.Index == entry.Index));
        Assert.True(entry.Confirm);
        Assert.NotNull(entry.LabelKey);
        Assert.NotNull(entry.ConfirmKey);
        Assert.Equal(CosemValueKind.Shaped, entry.ValueKind);
        Assert.NotNull(entry.Shape);
    });

    // The document gives "Delete all meters by communication type" two different methods.
    [Fact]
    public void No_command_deletes_by_type()
        => Assert.DoesNotContain(GoldcardCosem.Catalog.Entries, entry => entry.Obis == Commands && entry.Index is 0x86 or 0x88);

    [Fact]
    public void A_reboot_sends_null_data() => Assert.IsType<CosemNull>(GoldcardCosem.Catalog.Find("goldcard.reboot")!.Shape);

    /// <summary>A Ready profile of a Goldcard DCU, and the DCU number it is named by.</summary>
    internal async Task<(Guid Profile, string Number)> ReadyDcuAsync()
    {
        (Guid profile, _) = await new CosemCommandValidationTests(factory).ReadyProfileAsync();
        string number = "GC" + profile.ToString()[^10..].ToUpperInvariant();
        await new DeviceProfileCommandTests(factory).ExecuteAsync(
            """
            UPDATE cn.device_model SET kind = 'gateway' WHERE device_model_id = (SELECT device_model_id FROM cn.device_profile WHERE id = @profile);
            UPDATE cn.device_model_profile SET standard = 'goldcard-dcu' WHERE device_model_id = (SELECT device_model_id FROM cn.device_profile WHERE id = @profile);
            UPDATE cn.device_profile SET logical_device_name = 'GC' || upper(right(@profile::text, 10)) WHERE id = @profile;
            """,
            ("profile", profile));

        return (profile, number);
    }
}
