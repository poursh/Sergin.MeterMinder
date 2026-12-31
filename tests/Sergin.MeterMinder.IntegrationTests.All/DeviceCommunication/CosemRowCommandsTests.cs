using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>The buttons an attribute or method row offers, from the operator's rights. No database.</summary>
public sealed class CosemRowCommandsTests
{
    private static readonly CosemCatalog Catalog = Fid2CosemCatalog.Instance;

    private static readonly CosemRights ReadOnly = new(true, false, false);

    private static readonly CosemRights WriteOnly = new(false, true, false);

    private static readonly CosemRights Everything = new(true, true, true);

    [Fact]
    public void Read_only_operator_gets_get_only()
    {
        IReadOnlyList<CosemRowCommand> commands = Attribute("clock", 2, ReadOnly);

        CosemRowCommand get = Assert.Single(commands);
        Assert.Equal(CosemSendKind.Read, get.Sends);
        Assert.Null(get.CatalogEntry);
        Assert.Equal("0-0:1.0.0.255:a2:get", get.Key);
        Assert.Equal(CosemUiTexts.Get, get.Label);
    }

    [Fact]
    public void Write_only_operator_gets_curated_buttons_only()
    {
        IReadOnlyList<CosemRowCommand> clock = Attribute("clock", 2, WriteOnly);

        Assert.Collection(
            clock,
            main =>
            {
                Assert.Equal("clock.time.set", main.CatalogEntry);
                Assert.Equal(CosemSendKind.Write, main.Sends);
                Assert.False(main.Extra);
            },
            extra =>
            {
                Assert.Equal("clock.time.set-now", extra.CatalogEntry);
                Assert.True(extra.Extra);
                Assert.Equal(CosemUiTexts.SyncToHes, extra.Label);
            });
        Assert.Empty(Attribute("clock", 7, WriteOnly));
    }

    [Fact]
    public void Write_operator_gets_time_zone_set()
    {
        CosemRowCommand set = Assert.Single(Attribute("clock", 3, WriteOnly));

        Assert.Equal("clock.time-zone.set", set.CatalogEntry);
        Assert.Equal(CosemValueKind.TypedValue, set.ValueKind);
    }

    [Fact]
    public void Free_form_gets_set_on_every_attribute_but_logical_name()
    {
        var rights = new CosemRights(false, false, true);
        CosemObjectDefinition obj = Object("clock");

        foreach (CosemAttributeDefinition attribute in CosemInterfaceClasses.Find(obj.ClassId)!.Attributes)
        {
            IReadOnlyList<CosemRowCommand> commands = CosemRowCommands.ForAttribute(obj, attribute, Catalog, rights);
            if (attribute.Index == 1)
            {
                Assert.Empty(commands);
            }
            else
            {
                Assert.Equal(CosemSendKind.FreeForm, Assert.Single(commands).Sends);
            }
        }
    }

    // Its ordinary confirmation would go around the typed name.
    [Fact]
    public void A_strong_command_has_no_free_form_set_beside_it()
    {
        CosemObjectDefinition apn = GoldcardCosem.Objects.Find("0-0:96.50.25.255", 1)!;
        CosemObjectDefinition heartbeat = GoldcardCosem.Objects.Find("0-0:96.50.37.255", 1)!;
        var freeForm = new CosemRights(false, false, true);

        Assert.Empty(CosemRowCommands.ForAttribute(apn, apn.Attributes![0], GoldcardCosem.Catalog, freeForm));
        Assert.True(Assert.Single(CosemRowCommands.ForAttribute(apn, apn.Attributes[0], GoldcardCosem.Catalog, WriteOnly)).Strong);
        Assert.Single(CosemRowCommands.ForAttribute(heartbeat, heartbeat.Attributes![0], GoldcardCosem.Catalog, freeForm));
    }

    [Fact]
    public void Curated_entry_wins_over_free_form()
    {
        CosemRowCommand set = Assert.Single(Attribute("clock", 3, new CosemRights(false, true, true)));

        Assert.Equal(CosemSendKind.Write, set.Sends);
        Assert.Equal("clock.time-zone.set", set.CatalogEntry);
    }

    [Fact]
    public void Buffer_has_no_get()
    {
        IReadOnlyList<CosemRowCommand> commands = Attribute("profile.load-profile-1", 2, Everything);

        Assert.DoesNotContain(commands, c => c.Sends == CosemSendKind.Read);
    }

    [Fact]
    public void Buffer_row_has_by_date_and_last_rows_without_get()
    {
        IReadOnlyList<CosemRowCommand> commands = Attribute("profile.load-profile-1", 2, ReadOnly);

        Assert.Collection(
            commands,
            byDate =>
            {
                Assert.Equal("1-0:99.1.0.255:a2:by-date", byDate.Key);
                Assert.Equal(CosemSendKind.ReadByDate, byDate.Sends);
                Assert.Equal(CosemOperation.Get, byDate.Operation);
                Assert.False(byDate.Extra);
                Assert.Equal(CosemUiTexts.ByDate, byDate.Label);
            },
            lastRows =>
            {
                Assert.Equal("1-0:99.1.0.255:a2:last-rows", lastRows.Key);
                Assert.Equal(CosemSendKind.ReadLastRows, lastRows.Sends);
                Assert.Equal(CosemOperation.Get, lastRows.Operation);
                Assert.False(lastRows.Extra);
                Assert.Equal(CosemUiTexts.LastRows, lastRows.Label);
            });
    }

    [Fact]
    public void Buffer_row_of_a_meter_without_by_entry_has_by_date_alone()
    {
        CosemObjectDefinition obj = Object("profile.load-profile-1");
        CosemAttributeDefinition buffer = CosemInterfaceClasses.Find(obj.ClassId)!.Attributes.Single(a => a.Index == 2);

        CosemRowCommand only = Assert.Single(CosemRowCommands.ForAttribute(obj, buffer, Catalog, ReadOnly, meterReadsByEntry: false));

        Assert.Equal(CosemSendKind.ReadByDate, only.Sends);
    }

    [Fact]
    public void An_attribute_read_by_meter_offers_that_alone()
    {
        var attribute = new CosemAttributeDefinition(2, "buffer", "array", false, NeedsSelectiveAccess: true, ByMeter: true);
        var buffer = new CosemObjectDefinition("test.buffer", 7, 1, "1-0:99.1.0.255", Attributes: [attribute]);

        CosemRowCommand command = Assert.Single(CosemRowCommands.ForAttribute(buffer, attribute, CosemCatalog.Empty, Everything));

        Assert.Equal(("1-0:99.1.0.255:a2:by-meter", CosemSendKind.ReadByMeter, CosemOperation.Get), (command.Key, command.Sends, command.Operation));
        Assert.Equal(CosemUiTexts.ByMeter, command.Label);
        Assert.Empty(CosemRowCommands.ForAttribute(buffer, attribute, CosemCatalog.Empty, WriteOnly));
        Assert.Empty(CosemRowCommands.ForAttribute(buffer, attribute, CosemCatalog.Empty, Everything, meterAllowsRead: false));
    }

    // Its parameter is unknown, so a guessed one could do anything.
    [Fact]
    public void A_method_the_standard_lists_runs_by_its_own_command_only()
    {
        CosemObjectDefinition dcu = GoldcardCosem.Objects.Find("0-0:96.50.0.255", 1)!;
        CosemMethodDefinition reboot = dcu.Methods!.Single(method => method.Index == 0x8B);

        CosemRowCommand run = Assert.Single(CosemRowCommands.ForMethod(dcu, reboot, GoldcardCosem.Catalog, Everything));
        Assert.Equal(("goldcard.reboot", true), (run.CatalogEntry, run.Strong));
        Assert.NotNull(run.Shape);
        Assert.Empty(CosemRowCommands.ForMethod(dcu, reboot, CosemCatalog.Empty, Everything));
        Assert.Empty(CosemRowCommands.ForMethod(dcu, reboot, GoldcardCosem.Catalog, new CosemRights(true, false, true)));
    }

    // Integer 0 to security_activate asks for no security at all; a push takes just that.
    [Theory]
    [InlineData(64, "0-0:43.0.0.255", 1)]
    [InlineData(40, "0-0:25.9.0.255", 0)]
    public void A_method_that_needs_data_does_not_run_from_its_row(int classId, string obis, int version)
    {
        var obj = new CosemObjectDefinition("test", (ushort)classId, (byte)version, obis);
        CosemMethodDefinition method = CosemInterfaceClasses.Find(obj.ClassId, obj.Version)!.Methods[0];

        IReadOnlyList<CosemRowCommand> commands = CosemRowCommands.ForMethod(obj, method, CosemCatalog.Empty, new CosemRights(true, true, true));

        Assert.Equal(classId == 40, commands.Count == 1);
    }

    [Fact]
    public void A_secret_has_no_free_form_set()
    {
        CosemObjectDefinition password = GoldcardCosem.Objects.Find("0-0:96.50.30.255", 1)!;
        CosemAttributeDefinition value = Assert.Single(password.Attributes!);
        var freeForm = new CosemRights(true, false, true);

        Assert.Equal(CosemSendKind.Read, Assert.Single(CosemRowCommands.ForAttribute(password, value, GoldcardCosem.Catalog, freeForm)).Sends);
        Assert.Contains(CosemRowCommands.ForAttribute(password, value, GoldcardCosem.Catalog, Everything), command => command is { CatalogEntry: "goldcard.gprs-password.set", Strong: true });
    }

    [Fact]
    public void Buffer_row_without_read_right_has_no_buttons()
    {
        CosemObjectDefinition obj = Object("profile.load-profile-1");
        CosemAttributeDefinition buffer = CosemInterfaceClasses.Find(obj.ClassId)!.Attributes.Single(a => a.Index == 2);

        Assert.Empty(Attribute("profile.load-profile-1", 2, WriteOnly));
        Assert.Empty(CosemRowCommands.ForAttribute(obj, buffer, Catalog, ReadOnly, meterAllowsRead: false));
    }

    [Fact]
    public void Get_all_skips_buffer()
    {
        CosemObjectDefinition obj = Object("profile.load-profile-1");

        // The rule "Get all" reads by: the plain Get of each attribute.
        byte[] read =
        [
            .. CosemInterfaceClasses.Find(obj.ClassId)!.Attributes
                .SelectMany(attribute => CosemRowCommands.ForAttribute(obj, attribute, Catalog, Everything))
                .Where(command => command.Sends == CosemSendKind.Read && !command.Extra)
                .Select(command => command.Index),
        ];

        Assert.DoesNotContain((byte)2, read);
        Assert.Contains((byte)7, read);
    }

    [Fact]
    public void Register_value_has_get_scaled_extra()
    {
        IReadOnlyList<CosemRowCommand> commands = Attribute("register.active-energy-import", 2, ReadOnly);

        Assert.Equal(2, commands.Count);
        Assert.False(commands[0].Extra);
        Assert.True(commands[1].Extra);
        Assert.Equal("1-0:1.8.0.255:a2:scaled", commands[1].Key);
        Assert.Equal(CosemUiTexts.GetScaled, commands[1].Label);
    }

    [Fact]
    public void Disconnector_methods_are_curated_runs()
    {
        CosemObjectDefinition obj = Object("disconnector");
        CosemInterfaceClass cls = CosemInterfaceClasses.Find(obj.ClassId)!;

        CosemRowCommand disconnect = Assert.Single(CosemRowCommands.ForMethod(obj, cls.Methods[0], Catalog, WriteOnly));
        CosemRowCommand reconnect = Assert.Single(CosemRowCommands.ForMethod(obj, cls.Methods[1], Catalog, WriteOnly));

        Assert.Equal("disconnect.remote-disconnect", disconnect.CatalogEntry);
        Assert.Equal("disconnect.remote-reconnect", reconnect.CatalogEntry);
        Assert.Equal("0-0:96.3.10.255:m1:run", disconnect.Key);
        Assert.Equal(CosemValueKind.ActionZero, disconnect.ValueKind);
        Assert.Empty(CosemRowCommands.ForMethod(obj, cls.Methods[0], Catalog, ReadOnly));
    }

    [Fact]
    public void Free_form_only_operator_runs_with_confirmation()
    {
        CosemObjectDefinition obj = Object("disconnector");
        CosemMethodDefinition method = CosemInterfaceClasses.Find(obj.ClassId)!.Methods[0];

        CosemRowCommand run = Assert.Single(CosemRowCommands.ForMethod(obj, method, Catalog, new CosemRights(false, false, true)));

        Assert.Equal(CosemSendKind.FreeForm, run.Sends);
        Assert.Equal(CosemValueKind.ActionZero, run.ValueKind);
        Assert.True(run.Confirm);
    }

    [Fact]
    public void Free_form_set_confirms_and_picks_value_kind_by_data_type()
    {
        var rights = new CosemRights(false, false, true);

        CosemRowCommand typed = Assert.Single(Attribute("clock", 3, rights));
        CosemRowCommand free = Assert.Single(Attribute("clock", 5, rights));

        Assert.True(typed.Confirm);
        Assert.Equal(CosemValueKind.TypedValue, typed.ValueKind);
        Assert.True(free.Confirm);
        Assert.Equal(CosemValueKind.None, free.ValueKind);
    }

    private static CosemObjectDefinition Object(string key) =>
        Fid2CosemObjects.Instance.Objects.Single(o => o.Key == key);

    private static IReadOnlyList<CosemRowCommand> Attribute(string objectKey, byte index, CosemRights rights)
    {
        CosemObjectDefinition obj = Object(objectKey);
        CosemAttributeDefinition attribute = CosemInterfaceClasses.Find(obj.ClassId)!.Attributes.Single(a => a.Index == index);

        return CosemRowCommands.ForAttribute(obj, attribute, Catalog, rights);
    }
}
