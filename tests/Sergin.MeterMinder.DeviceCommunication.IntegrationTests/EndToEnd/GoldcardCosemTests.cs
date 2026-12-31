using System.Globalization;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using static Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support.InMemoryCosemRequestQueue;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.EndToEnd;

/// <summary>Every object and command of the Goldcard standard against the simulated DCU, which both come from one reading of the vendor document.</summary>
public sealed class GoldcardCosemTests
{
    private const string Dcu = ConnectorAndFleet.FirstGoldcard;
    private const string MeterList = "0-0:96.54.1.255";
    private const string Reboot = "goldcard.reboot";
    private const string OneMeter = """[{ "number": "175100000611", "group": "2", "type": "10", "signIn": "1", "secret": "S3cretS3cret" }]""";

    private static readonly TimeSpan wait = TimeSpan.FromSeconds(30);

    // What an operator would enter, for each command that takes a value.
    private static readonly Dictionary<string, string> values = new(StringComparer.Ordinal)
    {
        ["goldcard.backup-address.set"] = "\"10.0.0.2\"",
        ["goldcard.backup-port.set"] = "\"4059\"",
        ["goldcard.hes-address.set"] = "\"10.0.0.1\"",
        ["goldcard.hes-port.set"] = "\"4059\"",
        ["goldcard.apn.set"] = "\"internet\"",
        ["goldcard.gprs-user.set"] = "\"user\"",
        ["goldcard.gprs-password.set"] = "\"S3cretS3cret\"",
        ["goldcard.heartbeat.set"] = "\"90\"",
        ["goldcard.meters.set"] = OneMeter,
        ["goldcard.meters.delete"] = """["175100000611"]""",
        ["goldcard.log-url.set"] = "\"http://10.101.1.82:8080\"",
        ["goldcard.log.upload"] = "\"255\"",
        ["goldcard.image-type.set"] = """{ "kind": "1", "id": "7", "md5": "000102030405060708090A0B0C0D0E0F", "version": "V1.2" }""",
        ["goldcard.image.start"] = """{ "version": "V1.2", "size": "65536" }""",
        ["goldcard.image-types.set"] = """["GC-1P-100"]""",
        ["goldcard.image-meters.set"] = """["175800006421", "175800006422"]""",
    };

    [Fact]
    public async Task Every_command_and_every_read_succeeds()
    {
        await using ConnectorAndFleet system = await StartAsync();
        CosemCatalogEntry[] commands =
            [.. GoldcardCosem.Catalog.Entries.Where(entry => entry.Key.StartsWith("goldcard.", StringComparison.Ordinal) && entry.Key != Reboot)];

        foreach (CosemCatalogEntry command in commands)
        {
            AssertSucceeded(command.Key, await RunAsync(system, command));
        }

        foreach ((CosemObjectDefinition target, CosemAttributeDefinition attribute) in GoldcardCosem.Objects.Objects
            .Where(target => target.Attributes is not null).SelectMany(target => target.Attributes!, (target, attribute) => (target, attribute)))
        {
            RowState row = await GetAsync(system, target, attribute);

            AssertSucceeded($"{target.Key} {attribute.Index}", row);
            Assert.DoesNotContain("S3cret", row.ResultXml!, StringComparison.Ordinal);
            if (attribute.Shape is { } shape)
            {
                Assert.False(CosemShapeReader.ToTable(shape, row.ResultXml!).IsError, target.Key);
            }
        }

        Assert.Equal([255], system.GoldcardOf(0).LogUploads);
    }

    [Fact]
    public async Task Stored_rows_are_those_of_the_meter_asked_for()
    {
        await using ConnectorAndFleet system = await StartAsync();
        CosemObjectDefinition profile = GoldcardCosem.Objects.Find("1-0:99.1.0.255", 7)!;

        RowState row = await GetAsync(system, profile, profile.Attributes![0]);

        CosemShapeTable table = CosemShapeReader.ToTable(profile.Attributes[0].Shape!, row.ResultXml!).Value;
        Assert.NotEmpty(table.Rows);
        Assert.All(table.Rows, cells => Assert.Equal(ConnectorAndFleet.FirstGoldcardMeter, cells[1].Text));
    }

    [Fact]
    public async Task A_rebooted_dcu_comes_back()
    {
        await using ConnectorAndFleet system = await StartAsync();

        RowState row = await RunAsync(system, GoldcardCosem.Catalog.Find(Reboot)!);

        Assert.True(row.Status == Status.Succeeded || row.Error == DeviceProfileTexts.ConnectionLost.Default, row.Error);
        await system.WaitForAsync(_ => system.GoldcardOf(0).Logins == 2, wait);
        Assert.Equal(1, system.GoldcardOf(0).Reboots);
        AssertSucceeded("read after the reboot", await MeterListAsync(system));
    }

    [Fact]
    public async Task A_meter_list_over_the_pdu_size_changes_nothing()
    {
        await using ConnectorAndFleet system = await StartAsync();
        system.Profiles.SetMaxPduSize(Dcu, 256);
        string before = (await MeterListAsync(system)).ResultXml!;
        var many = new JsonArray([.. Enumerable.Range(0, 10).Select(i => (JsonNode)new JsonObject
        {
            ["number"] = (175_100_000_611 + i).ToString(CultureInfo.InvariantCulture), ["group"] = "1", ["type"] = "10", ["signIn"] = "0",
        })]);

        RowState row = await RunAsync(system, GoldcardCosem.Catalog.Find("goldcard.meters.set")!, many.ToJsonString());

        Assert.Equal((Status.Failed, DeviceProfileTexts.CosemRequestTooLarge.Default), (row.Status, row.Error));
        Assert.Equal(before, (await MeterListAsync(system)).ResultXml);
        Assert.Equal(2, XElement.Parse(before).Elements().Count());
    }

    private static async Task<ConnectorAndFleet> StartAsync()
    {
        ConnectorAndFleet system = await ConnectorAndFleet.StartConnectorAsync();
        await system.AddGoldcardAsync(2, new() { ["RedialDelaySeconds"] = "0.2" });
        await system.WaitForAsync(online => online.Gateways.Any(gateway => gateway.Name == Dcu && gateway.Slots is not null), wait);
        return system;
    }

    /// <summary>Sends the command as the page and the task do: the value from its JSON, protected when it has a secret.</summary>
    private static async Task<RowState> RunAsync(ConnectorAndFleet system, CosemCatalogEntry command, string? json = null)
    {
        json ??= values.GetValueOrDefault(command.Key);
        JsonNode? entered = json is null ? null : JsonNode.Parse(json);
        string value = command.Shape is { } shape ? CosemShapeWriter.ToXml(shape, entered).Value : CosemData.Integer(0);
        bool secret = command.Shape is { } described && CosemShapeSecrets.Has(described);

        return await system.Requests.WaitForFinalAsync(
            system.Requests.Add(
                Dcu, command.Operation, command.ClassId, command.Obis, command.Index, secret ? TestCosemSecrets.Protector.Protect(value) : value,
                valueIsProtected: secret, standard: GoldcardDcuStandard.StandardCode.Value),
            wait);
    }

    private static async Task<RowState> GetAsync(ConnectorAndFleet system, CosemObjectDefinition target, CosemAttributeDefinition attribute)
    {
        (byte Selector, string Parameters)? selection = attribute.ByMeter
            ? CosemAccessSelection.Build(new CosemMeterSelection(ConnectorAndFleet.FirstGoldcardMeter, DateTime.UtcNow.AddDays(-3), DateTime.UtcNow.AddDays(1)))
            : null;

        return await system.Requests.WaitForFinalAsync(
            system.Requests.Add(
                Dcu, CosemOperation.Get, target.ClassId, target.Obis, attribute.Index, accessSelector: selection?.Selector, accessXml: selection?.Parameters,
                standard: GoldcardDcuStandard.StandardCode.Value),
            wait);
    }

    private static Task<RowState> MeterListAsync(ConnectorAndFleet system)
    {
        CosemObjectDefinition list = GoldcardCosem.Objects.Find(MeterList, 1)!;
        return GetAsync(system, list, list.Attributes![0]);
    }

    private static void AssertSucceeded(string what, RowState row)
        => Assert.True(row.Status == Status.Succeeded, $"{what}: {row.Status} {row.ResultCode} {row.Error}");
}
