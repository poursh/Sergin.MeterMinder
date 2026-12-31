using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>The COSEM objects and requests of a Goldcard DCU, as its vendor document lists them.</summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class GoldcardCosemTests(SerginWebApiFactory<Program> factory)
{
    private const string Commands = "0-0:96.50.0.255";

    private static IEnumerable<CosemCatalogEntry> Own => GoldcardCosem.Catalog.Entries.Where(entry => entry.Key.StartsWith("goldcard.", StringComparison.Ordinal));

    // Class, OBIS code, class version.
    private static readonly string[] documented =
    [
        "8 0-0:1.0.0.255 0", "1 0-0:96.1.0.255 0", "1 0-0:96.1.9.255 0",
        "1 0-0:96.50.25.255 0", "1 0-0:96.50.29.255 0", "1 0-0:96.50.30.255 0", "1 0-0:96.50.37.255 0",
        "1 0-0:96.50.23.255 0", "1 0-0:96.50.24.255 0", "1 0-0:96.50.21.255 0", "1 0-0:96.50.22.255 0",
        "1 0-0:96.54.1.255 0", "1 0-1:96.1.187.255 0", "1 0-0:96.50.0.255 0",
        "7 1-0:99.1.0.255 1", "7 1-0:99.2.0.255 1", "7 1-0:99.1.1.255 1", "7 1-0:99.1.2.255 1", "7 1-0:99.1.3.255 1", "7 0-0:98.1.0.255 1",
        "7 0-0:99.98.0.255 1", "7 0-0:99.98.1.255 1", "7 0-0:99.98.2.255 1", "7 0-0:99.98.4.255 1",
        "49 0-0:25.8.0.255 0", "1 0-128:96.60.0.255 0", "18 0-128:44.0.0.255 0", "18 0-0:25.8.0.255 0",
    ];

    // Operation, class, OBIS code, attribute or method. A strong one asks for the DCU number.
    private static readonly string[] offered =
    [
        "goldcard.apn.set Set 1 0-0:96.50.25.255 2 strong",
        "goldcard.gprs-user.set Set 1 0-0:96.50.29.255 2 strong",
        "goldcard.gprs-password.set Set 1 0-0:96.50.30.255 2 strong",
        "goldcard.heartbeat.set Set 1 0-0:96.50.37.255 2",
        "goldcard.hes-address.set Set 1 0-0:96.50.23.255 2 strong",
        "goldcard.hes-port.set Set 1 0-0:96.50.24.255 2 strong",
        "goldcard.backup-address.set Set 1 0-0:96.50.21.255 2 strong",
        "goldcard.backup-port.set Set 1 0-0:96.50.22.255 2 strong",
        "goldcard.meters.set Set 1 0-0:96.54.1.255 2 strong",
        "goldcard.log-url.set Set 49 0-0:25.8.0.255 6",
        "goldcard.image-type.set Set 1 0-128:96.60.0.255 2",
        "goldcard.image-types.set Set 18 0-0:25.8.0.255 3",
        "goldcard.image-meters.set Set 18 0-0:25.8.0.255 4",
        "goldcard.reboot Action 1 0-0:96.50.0.255 139 strong",
        "goldcard.meters.delete Action 1 0-0:96.50.0.255 129 strong",
        "goldcard.log.upload Action 49 0-0:25.8.0.255 1",
        "goldcard.image.start Action 18 0-128:44.0.0.255 1",
        "goldcard.image.verify Action 18 0-128:44.0.0.255 3",
        "goldcard.image.activate Action 18 0-128:44.0.0.255 4 strong",
    ];

    [Fact]
    public void The_objects_are_those_of_the_document()
    {
        Assert.Equal(28, documented.Length);
        Assert.Equal(documented.Order(StringComparer.Ordinal), GoldcardCosem.Objects.Objects.Select(item => $"{item.ClassId} {item.Obis} {item.Version}").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_commands_are_those_of_the_document()
    {
        Assert.Equal(11, offered.Count(command => command.EndsWith(" strong", StringComparison.Ordinal)));
        Assert.Equal(
            offered.Order(StringComparer.Ordinal),
            Own.Select(entry => $"{entry.Key} {entry.Operation} {entry.ClassId} {entry.Obis} {entry.Index}{(entry.Strong ? " strong" : string.Empty)}").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Every_text_the_standard_names_is_declared()
    {
        TextCatalog texts = factory.Services.GetRequiredService<TextCatalog>();
        IEnumerable<string?> keys =
        [
            .. GoldcardCosem.ClassNameKeys.Values, .. GoldcardCosem.Objects.Objects.Where(item => item.ClassId != ClockCosem.ClassId).Select(item => item.NameKey),
            .. GoldcardCosem.Objects.Objects.SelectMany(item => item.Methods ?? []).Select(method => method.HelpKey), .. Own.SelectMany(entry => new[] { entry.LabelKey, entry.ConfirmKey }),
        ];

        Assert.All(keys, key => Assert.True(key is not null && texts.TryGet(key, out _), key));
    }

    // Sending a file is thousands of requests, so its method is there to read about only.
    [Fact]
    public void Sending_a_block_of_a_file_is_explained_and_not_offered()
    {
        CosemObjectDefinition image = GoldcardCosem.Objects.Find("0-128:44.0.0.255", 18)!;

        Assert.NotNull(image.Methods!.Single(method => method.Index == 2).HelpKey);
        Assert.DoesNotContain(GoldcardCosem.Catalog.Entries, entry => entry.ClassId == 18 && entry is { Operation: CosemOperation.Action, Index: 2 });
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
        Assert.Equal(entry.Key is "goldcard.image.verify" or "goldcard.image.activate" ? CosemValueKind.ActionZero : CosemValueKind.Shaped, entry.ValueKind);
        Assert.Equal(entry.ValueKind == CosemValueKind.Shaped, entry.Shape is not null);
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
            UPDATE dc.device_model SET kind = 'gateway' WHERE device_model_id = (SELECT device_model_id FROM dc.device_profile WHERE id = @profile);
            UPDATE dc.device_model_profile SET standard = 'goldcard-dcu' WHERE device_model_id = (SELECT device_model_id FROM dc.device_profile WHERE id = @profile);
            UPDATE dc.device_profile SET logical_device_name = 'GC' || upper(right(@profile::text, 10)) WHERE id = @profile;
            """,
            ("profile", profile));

        return (profile, number);
    }
}
