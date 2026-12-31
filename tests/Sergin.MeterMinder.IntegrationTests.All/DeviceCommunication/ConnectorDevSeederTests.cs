using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The Development seed the Connector host runs before the listener: FID2 model profiles holding the test keys as defaults
/// for the simulator's models (found in the copy of DeviceManagement's names), Ready profiles for the simulator's range of
/// names that inherit those keys (or, for a device the copy does not know, hold them), the live default connection profile
/// (created as "FID2 development" when there is none), and nothing more on a second run. Also a Goldcard DCU and its meters.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class ConnectorDevSeederTests(SerginWebApiFactory<Program> factory)
{
    private const string EncryptionKeyHex = "000102030405060708090A0B0C0D0E0F";
    private const string AuthenticationKeyHex = "D0D1D2D3D4D5D6D7D8D9DADBDCDDDEDF";
    private const string MasterKeyHex = "00112233445566778899AABBCCDDEEFF";

    [Fact]
    public async Task DevSeed_CreatesReadyProfilesForTheSimulatorRange()
    {
        ConnectorDevSeedOptions options = Options(UniquePrefix(), count: 5);

        await Seeder(options).StartAsync(CancellationToken.None);

        IReadOnlyList<(Guid Id, string Name)> rows = await ProfilesNamedAsync(options.NamePrefix);
        Assert.Equal(
            Enumerable.Range(0, 5).Select(i => $"{options.NamePrefix}{options.FirstSerial + (uint)i:D8}"),
            rows.Select(r => r.Name).Order(StringComparer.Ordinal));

        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
        foreach ((Guid id, _) in rows)
        {
            DeviceProfile? profile = await profiles.GetAsync(new DeviceProfileId(id));
            Assert.NotNull(profile);
            Assert.Equal(DeviceProfileStatus.Ready, profile.Status);
            Assert.Equal(Convert.FromHexString(EncryptionKeyHex), profile.EncryptionKey!.Value);
            Assert.Equal(Convert.FromHexString(AuthenticationKeyHex), profile.AuthenticationKey!.Value);
            Assert.Equal(Convert.FromHexString(MasterKeyHex), profile.MasterKey!.Value);
            Assert.Null(profile.HighestPushCounter);
        }

        Assert.True(await HasLiveDefaultAsync());
    }

    [Fact]
    public async Task DevSeed_RunTwice_AddsNothing()
    {
        ConnectorDevSeedOptions options = Options(UniquePrefix(), count: 3);

        await Seeder(options).StartAsync(CancellationToken.None);
        IReadOnlyList<(Guid Id, string Name)> first = await ProfilesNamedAsync(options.NamePrefix);
        await Seeder(options).StartAsync(CancellationToken.None);
        IReadOnlyList<(Guid Id, string Name)> second = await ProfilesNamedAsync(options.NamePrefix);

        Assert.Equal(3, first.Count);
        Assert.Equal(first.Select(r => r.Id).Order(), second.Select(r => r.Id).Order());
    }

    [Fact]
    public async Task DevSeed_ARangeOverlappingAnEarlierOne_AddsOnlyTheNewNames()
    {
        ConnectorDevSeedOptions options = Options(UniquePrefix(), count: 2);
        await Seeder(options).StartAsync(CancellationToken.None);

        options.Count = 4;
        await Seeder(options).StartAsync(CancellationToken.None);

        Assert.Equal(4, (await ProfilesNamedAsync(options.NamePrefix)).Count);
    }

    // dev-seed.sql gives the simulator's devices the id Postgres derives here; the profile must name the same one.
    [Fact]
    public async Task DevSeed_NamesTheDeviceIdDevSeedSqlDerivesFromTheName()
    {
        ConnectorDevSeedOptions options = Options(UniquePrefix(), count: 3);

        await Seeder(options).StartAsync(CancellationToken.None);

        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT count(*) FILTER (WHERE device_id = substr(encode(sha256(convert_to(logical_device_name, 'UTF8')), 'hex'), 1, 32)::uuid),
                   count(*)
            FROM dc.device_profile
            WHERE deleted_at_utc IS NULL AND starts_with(logical_device_name, @prefix);
            """;
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "prefix";
        parameter.Value = options.NamePrefix;
        command.Parameters.Add(parameter);
        await using DbDataReader reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(3L, reader.GetInt64(1));
        Assert.Equal(3L, reader.GetInt64(0));
    }

    // dev-seed.sql writes the copy rows of the simulator's models and devices; the seed opens the models' FID2 profiles with the
    // test keys as defaults, and the devices' profiles on them, inheriting the keys and deriving their titles.
    [Fact]
    public async Task Seed_OpensFid2ModelProfilesWithKeys_DevicesHaveNoOwnKeys_AndAreReady()
    {
        ConnectorDevSeedOptions options = Options(UniquePrefix(), count: 2);
        IReadOnlyList<Guid> models = await ArrangeCopyAsync(options);

        await Seeder(options).StartAsync(CancellationToken.None);

        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceModelProfileRepository modelProfiles = scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>();
        foreach (Guid model in models)
        {
            DeviceModelProfile? modelProfile = await modelProfiles.GetByModelAsync(new DeviceModelReference(model));
            Assert.NotNull(modelProfile);
            Assert.Equal(Fid2Standard.StandardCode, modelProfile.Standard);
            Assert.Equal(Convert.FromHexString(EncryptionKeyHex), modelProfile.EncryptionKey!.Value);
            Assert.Equal(Convert.FromHexString(AuthenticationKeyHex), modelProfile.AuthenticationKey!.Value);
            Assert.Equal(Convert.FromHexString(MasterKeyHex), modelProfile.MasterKey!.Value);
        }

        IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
        for (int index = 0; index < options.Count; index++)
        {
            var name = new LogicalDeviceName(NameOf(options, index));
            DeviceProfile? profile = await profiles.GetByDeviceAsync(new DeviceReference(ConnectorDevSeedOptions.DeviceIdOf(name.Value)));
            Assert.NotNull(profile);
            Assert.Equal(name, profile.LogicalDeviceName);
            Assert.Equal(models[index % models.Count], profile.DeviceModelId?.Value);
            Assert.Null(profile.EncryptionKey);
            Assert.Null(profile.AuthenticationKey);
            Assert.Null(profile.MasterKey);
            Assert.Null(profile.ConnectionProfileId);
            Assert.Equal(Fid2Standard.Derive(name), profile.SystemTitle);
            Assert.Equal(DeviceProfileStatus.Ready, profile.Status);
        }

        // The simulator's first meter, whose title the brief names.
        Assert.Equal(
            Convert.FromHexString("5352470170989681"),
            Fid2Standard.Derive(new LogicalDeviceName("SRG0010710000001")).Value);
    }

    [Fact]
    public async Task Seed_IsIdempotent()
    {
        ConnectorDevSeedOptions options = Options(UniquePrefix(), count: 2);
        IReadOnlyList<Guid> models = await ArrangeCopyAsync(options);

        await Seeder(options).StartAsync(CancellationToken.None);
        IReadOnlyList<(Guid Id, string Name)> first = await ProfilesNamedAsync(options.NamePrefix);
        long firstModelProfiles = await ModelProfileCountAsync(models);
        await ExecuteAsync(
            "UPDATE dc.device_profile SET highest_push_counter = 7 WHERE starts_with(logical_device_name, @prefix);",
            ("prefix", options.NamePrefix));

        await Seeder(options).StartAsync(CancellationToken.None);

        IReadOnlyList<(Guid Id, string Name)> second = await ProfilesNamedAsync(options.NamePrefix);
        Assert.Equal(2, first.Count);
        Assert.Equal(first.Select(r => r.Id).Order(), second.Select(r => r.Id).Order());
        Assert.Equal(2L, firstModelProfiles);
        Assert.Equal(2L, await ModelProfileCountAsync(models));
        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
        foreach ((Guid id, _) in second)
        {
            DeviceProfile profile = (await profiles.GetAsync(new DeviceProfileId(id)))!;
            Assert.Equal(DeviceProfileStatus.Ready, profile.Status);
            Assert.Null(profile.EncryptionKey);
            Assert.Equal(7u, profile.HighestPushCounter);
        }
    }

    // A database seeded before the model profiles has the simulator's profiles holding the test keys themselves, with no
    // model: the seed attaches each to its model and clears its own keys, which equal the model's defaults, so the counter stays.
    [Fact]
    public async Task Seed_AProfileSeededBeforeTheModelProfiles_InheritsAndKeepsItsCounter()
    {
        ConnectorDevSeedOptions options = Options(UniquePrefix(), count: 1);
        await Seeder(options).StartAsync(CancellationToken.None);
        (Guid id, _) = Assert.Single(await ProfilesNamedAsync(options.NamePrefix));
        await ExecuteAsync("UPDATE dc.device_profile SET highest_push_counter = 9 WHERE id = @id;", ("id", id));
        IReadOnlyList<Guid> models = await ArrangeCopyAsync(options);

        await Seeder(options).StartAsync(CancellationToken.None);

        using IServiceScope scope = factory.Services.CreateScope();
        DeviceProfile profile = (await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetAsync(new DeviceProfileId(id)))!;
        Assert.Equal(models[0], profile.DeviceModelId?.Value);
        Assert.Null(profile.EncryptionKey);
        Assert.Null(profile.AuthenticationKey);
        Assert.Null(profile.MasterKey);
        Assert.Equal(9u, profile.HighestPushCounter);
        Assert.Equal(DeviceProfileStatus.Ready, profile.Status);
    }

    // A key someone set on a seeded device after the seed is theirs: a restart's seed leaves it, and the counter, alone.
    [Fact]
    public async Task Seed_AnOwnKeyDifferentFromTheTestKeys_IsKeptWithItsCounter()
    {
        ConnectorDevSeedOptions options = Options(UniquePrefix(), count: 1);
        await ArrangeCopyAsync(options);
        await Seeder(options).StartAsync(CancellationToken.None);
        (Guid id, _) = Assert.Single(await ProfilesNamedAsync(options.NamePrefix));
        byte[] own = Convert.FromHexString("303132333435363738393A3B3C3D3E3F");
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            IDeviceProfileRepository repository = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
            DeviceProfile edited = (await repository.GetAsync(new DeviceProfileId(id)))!;
            DeviceModelProfile? model = await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>()
                .GetByModelAsync(edited.DeviceModelId!);
            edited.SetKeys(new DeviceKey(own), null, null, model);
            await scope.ServiceProvider.GetRequiredService<Sergin.MeterMinder.DeviceCommunication.Application.IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
        }

        await ExecuteAsync("UPDATE dc.device_profile SET highest_push_counter = 11 WHERE id = @id;", ("id", id));

        await Seeder(options).StartAsync(CancellationToken.None);

        using IServiceScope check = factory.Services.CreateScope();
        DeviceProfile profile = (await check.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetAsync(new DeviceProfileId(id)))!;
        Assert.Equal(own, profile.EncryptionKey!.Value);
        Assert.Equal(11u, profile.HighestPushCounter);
        Assert.Equal(DeviceProfileStatus.Ready, profile.Status);
    }

    // dev-seed.sql puts the DCU and its meters in the copy; the seed gives the meters their link and the address the simulated
    // DCU knows them by.
    [Fact]
    public async Task Seeder_sets_the_address_of_each_gateway_meter()
    {
        ConnectorDevSeedOptions options = await ArrangeGatewayAsync(meters: 3);

        await Seeder(options).StartAsync(CancellationToken.None);

        DeviceProfile gateway = (await ProfileNamedAsync(options.Gateways.NameOf(0)))!;
        Assert.Equal(DeviceProfileStatus.Ready, gateway.Status);
        Assert.Null(gateway.EncryptionKey);
        Assert.Null(gateway.GatewayDeviceId);
        foreach (uint serial in options.Gateways.MeterSerialsOf(0))
        {
            DeviceProfile meter = (await ProfileNamedAsync(options.NameOf(serial)))!;
            Assert.Equal(gateway.DeviceId, meter.GatewayDeviceId);
            Assert.Equal((byte)0, meter.GatewayNetworkId!.Value);
            Assert.Equal($"{serial:X8}", meter.GatewayPhysicalAddress?.ToString());
            Assert.Equal(DeviceProfileStatus.Ready, meter.Status);
        }

        // The simulator's first meter behind its first DCU.
        Assert.Equal([0x00, 0x98, 0x9A, 0x69], ConnectorDevSeedGatewayOptions.AddressOf(10_001_001));
    }

    [Fact]
    public async Task Seeder_keeps_an_address_set_by_hand()
    {
        ConnectorDevSeedOptions options = await ArrangeGatewayAsync(meters: 3);
        await Seeder(options).StartAsync(CancellationToken.None);
        string[] names = [.. options.Gateways.MeterSerialsOf(0).Select(options.NameOf)];
        await ExecuteAsync(
            "UPDATE dc.device_profile SET gateway_physical_address = '\\x0A01' WHERE logical_device_name = @name;", ("name", names[0]));

        // Registered again, so with no address; and the address it would get is another meter's now.
        await ExecuteAsync(
            """
            UPDATE dc.device_profile SET gateway_physical_address = NULL, gateway_network_id = NULL WHERE logical_device_name = @cleared;
            UPDATE dc.device_profile SET gateway_physical_address = '\x00989A6A' WHERE logical_device_name = @taker;
            """,
            ("cleared", names[1]),
            ("taker", names[2]));

        await Seeder(options).StartAsync(CancellationToken.None);

        Assert.Equal("0A01", (await ProfileNamedAsync(names[0]))!.GatewayPhysicalAddress?.ToString());
        Assert.Null((await ProfileNamedAsync(names[1]))!.GatewayPhysicalAddress);
        Assert.Equal("00989A6A", (await ProfileNamedAsync(names[2]))!.GatewayPhysicalAddress?.ToString());
    }

    // An unregistering reaches the profile with its time, so the seed knows that DeviceManagement has spoken.
    [Fact]
    public async Task Seeder_keeps_a_meter_unregistered_by_hand()
    {
        ConnectorDevSeedOptions options = await ArrangeGatewayAsync(meters: 1);
        await Seeder(options).StartAsync(CancellationToken.None);
        string name = options.NameOf(options.Gateways.FirstMeterSerial);
        await ExecuteAsync(
            """
            UPDATE dc.device_profile
            SET gateway_device_id = NULL, gateway_physical_address = NULL, gateway_network_id = NULL, gateway_source_at_utc = now()
            WHERE logical_device_name = @name;
            """,
            ("name", name));

        await Seeder(options).StartAsync(CancellationToken.None);

        DeviceProfile meter = (await ProfileNamedAsync(name))!;
        Assert.Null(meter.GatewayDeviceId);
        Assert.Null(meter.GatewayPhysicalAddress);
    }

    [Fact]
    public async Task Seeding_twice_changes_nothing()
    {
        ConnectorDevSeedOptions options = await ArrangeGatewayAsync(meters: 2);
        await Seeder(options).StartAsync(CancellationToken.None);
        IReadOnlyList<string> first = await RowVersionsAsync(options);

        await Seeder(options).StartAsync(CancellationToken.None);

        Assert.Equal(1 + 1 + 2, first.Count);
        Assert.Equal(first, await RowVersionsAsync(options));
    }

    // Without its model the DCU would be taken for a meter, and a meter with no link would wait for its own connection.
    [Fact]
    public async Task Gateway_the_copy_does_not_know_is_left_out_with_its_meters()
    {
        ConnectorDevSeedOptions options = GatewayOptions(meters: 2);

        await Seeder(options).StartAsync(CancellationToken.None);

        Assert.Single(await ProfilesNamedAsync(options.NamePrefix));
        Assert.Empty(await ProfilesNamedAsync(options.Gateways.NamePrefix));
    }

    // dev-seed.sql puts the Goldcard DCU and its meters in the copy; the seed gives the DCU's model its standard, sign-in and
    // password, and the meters their link and address. The meters need nothing else: the DCU signs in for them.
    [Fact]
    public async Task Seeds_a_ready_goldcard_dcu_and_its_meters()
    {
        (ConnectorDevSeedOptions options, Guid dcuModel, Guid meterModel) = await ArrangeGoldcardAsync();

        await Seeder(options).StartAsync(CancellationToken.None);

        DeviceModelProfile dcus = (await ModelProfileAsync(dcuModel))!;
        Assert.Equal(GoldcardDcuStandard.StandardCode, dcus.Standard);
        Assert.Equal("12345678", dcus.Password?.Value);
        ConnectionProfile connection = await ConnectionProfileAsync(dcus.ConnectionProfileId!);
        Assert.Equal(("Goldcard LLS", (ushort)1, false), (connection.Name.Value, connection.ClientSap.Value, connection.IsDefault));

        DeviceModelProfile meters = (await ModelProfileAsync(meterModel))!;
        Assert.Equal(DeviceStandardCode.Generic, meters.Standard);
        Assert.Null(meters.ConnectionProfileId);
        Assert.Null(meters.Password);

        DeviceProfile dcu = (await ProfileNamedAsync(options.Goldcard.NameOf(0)))!;
        Assert.Equal(options.Goldcard.NameOf(0), dcu.LogicalDeviceName?.Value);
        Assert.Equal(DeviceProfileStatus.Ready, dcu.Status);
        Assert.Null(dcu.Password);
        Assert.Null(dcu.ConnectionProfileId);

        string[] numbers = [.. options.Goldcard.MeterNumbersOf(0)];
        Assert.Equal(3, numbers.Length);
        foreach (string number in numbers)
        {
            DeviceProfile meter = (await ProfileNamedAsync(number))!;
            Assert.Equal(dcu.DeviceId, meter.GatewayDeviceId);
            Assert.Equal((byte)0, meter.GatewayNetworkId!.Value);
            Assert.Equal(Encoding.ASCII.GetBytes(number), meter.GatewayPhysicalAddress!.Value);
            Assert.Null(meter.EncryptionKey);
            Assert.Equal(DeviceProfileStatus.Ready, meter.Status);
        }

        // The simulator's DCU and its first meter.
        var defaults = new ConnectorDevSeedGoldcardOptions();
        Assert.Equal(("GCED90000005", "175800006421"), (defaults.NameOf(0), defaults.MeterNumbersOf(0).First()));
    }

    [Fact]
    public async Task Second_run_changes_nothing()
    {
        (ConnectorDevSeedOptions options, Guid dcuModel, Guid meterModel) = await ArrangeGoldcardAsync();
        await Seeder(options).StartAsync(CancellationToken.None);
        IReadOnlyList<string> first = await GoldcardRowVersionsAsync(options, dcuModel, meterModel);

        await Seeder(options).StartAsync(CancellationToken.None);

        // The connection profile, both model profiles, the DCU and its three meters.
        Assert.Equal(1 + 2 + 1 + 3, first.Count);
        Assert.Equal(first, await GoldcardRowVersionsAsync(options, dcuModel, meterModel));
    }

    [Fact]
    public async Task Keeps_a_password_someone_changed()
    {
        (ConnectorDevSeedOptions options, Guid dcuModel, _) = await ArrangeGoldcardAsync();
        await Seeder(options).StartAsync(CancellationToken.None);
        await EditAsync(async (models, profiles) =>
        {
            (await models.GetByModelAsync(new DeviceModelReference(dcuModel)))!.SetDefaultPassword(new DevicePassword("of the model"));
            (await profiles.GetByDeviceAsync(DeviceOf(options.Goldcard.NameOf(0))))!.SetPassword(new DevicePassword("of the DCU"));
        });

        await Seeder(options).StartAsync(CancellationToken.None);

        Assert.Equal("of the model", (await ModelProfileAsync(dcuModel))!.Password?.Value);
        Assert.Equal("of the DCU", (await ProfileNamedAsync(options.Goldcard.NameOf(0)))!.Password?.Value);
    }

    [Fact]
    public async Task Keeps_a_goldcard_password_someone_cleared()
    {
        (ConnectorDevSeedOptions options, Guid dcuModel, _) = await ArrangeGoldcardAsync();
        await Seeder(options).StartAsync(CancellationToken.None);
        await EditAsync(async (models, _) => (await models.GetByModelAsync(new DeviceModelReference(dcuModel)))!.ClearDefaultPassword());

        await Seeder(options).StartAsync(CancellationToken.None);

        Assert.Null((await ModelProfileAsync(dcuModel))!.Password);
    }

    // Then it holds the same values as one that Sync opened, and only its modified time tells them apart.
    [Fact]
    public async Task Keeps_a_goldcard_model_profile_someone_reset_completely()
    {
        (ConnectorDevSeedOptions options, Guid dcuModel, Guid meterModel) = await ArrangeGoldcardAsync();
        await Seeder(options).StartAsync(CancellationToken.None);
        await EditAsync(async (models, _) =>
        {
            DeviceModelProfile dcus = (await models.GetByModelAsync(new DeviceModelReference(dcuModel)))!;
            dcus.Update(DeviceStandardCode.Generic, connectionProfileId: null);
            dcus.ClearDefaultPassword();
        });
        IReadOnlyList<string> reset = await GoldcardRowVersionsAsync(options, dcuModel, meterModel);

        await Seeder(options).StartAsync(CancellationToken.None);

        DeviceModelProfile profile = (await ModelProfileAsync(dcuModel))!;
        Assert.Equal(DeviceStandardCode.Generic, profile.Standard);
        Assert.Null(profile.ConnectionProfileId);
        Assert.Null(profile.Password);
        Assert.Equal(reset, await GoldcardRowVersionsAsync(options, dcuModel, meterModel));
    }

    [Fact]
    public async Task Keeps_a_goldcard_standard_connection_profile_and_address_someone_changed()
    {
        (ConnectorDevSeedOptions options, Guid dcuModel, Guid meterModel) = await ArrangeGoldcardAsync();
        await Seeder(options).StartAsync(CancellationToken.None);
        string meter = options.Goldcard.MeterNumbersOf(0).First();
        await EditAsync(async (models, profiles) =>
        {
            (await models.GetByModelAsync(new DeviceModelReference(dcuModel)))!.Update(DeviceStandardCode.Generic, connectionProfileId: null);
            (await models.GetByModelAsync(new DeviceModelReference(meterModel)))!.Update(Fid2Standard.StandardCode, connectionProfileId: null);
            (await profiles.GetByDeviceAsync(DeviceOf(meter)))!.SetGatewayAddress(new GatewayNetworkId(0), new GatewayPhysicalAddress([0x0A, 0x01]));
        });

        await Seeder(options).StartAsync(CancellationToken.None);

        DeviceModelProfile dcus = (await ModelProfileAsync(dcuModel))!;
        Assert.Equal(DeviceStandardCode.Generic, dcus.Standard);
        Assert.Null(dcus.ConnectionProfileId);
        Assert.Equal(Fid2Standard.StandardCode, (await ModelProfileAsync(meterModel))!.Standard);
        Assert.Equal("0A01", (await ProfileNamedAsync(meter))!.GatewayPhysicalAddress?.ToString());
    }

    // Sync opens a model's profile Generic and empty, and a device's without a name, since neither standard here names one.
    [Fact]
    public async Task Sets_up_goldcard_profiles_that_sync_opened_first()
    {
        (ConnectorDevSeedOptions options, Guid dcuModel, Guid meterModel) = await ArrangeGoldcardAsync();
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            IDeviceModelProfileRepository models = scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>();
            IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
            models.Insert(DeviceModelProfile.Open(new DeviceModelReference(dcuModel)));
            profiles.Insert(DeviceProfile.Open(DeviceOf(options.Goldcard.NameOf(0)), new DeviceModelReference(dcuModel), name: null));
            foreach (string number in options.Goldcard.MeterNumbersOf(0))
            {
                profiles.Insert(DeviceProfile.Open(DeviceOf(number), new DeviceModelReference(meterModel), name: null));
            }

            await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
        }

        await Seeder(options).StartAsync(CancellationToken.None);

        foreach (string name in options.Goldcard.MeterNumbersOf(0).Prepend(options.Goldcard.NameOf(0)))
        {
            Assert.Equal((name, DeviceProfileStatus.Ready), await NameAndStatusAsync(name));
        }
    }

    [Fact]
    public async Task Leaves_goldcard_out_until_the_copy_knows_it()
    {
        ConnectorDevSeedOptions options = GoldcardOptions();

        await Seeder(options).StartAsync(CancellationToken.None);

        Assert.Null(await ProfileNamedAsync(options.Goldcard.NameOf(0)));
        Assert.Null(await ProfileNamedAsync(options.Goldcard.MeterNumbersOf(0).First()));

        await CopyGoldcardAsync(options);
        await Seeder(options).StartAsync(CancellationToken.None);

        Assert.Equal(DeviceProfileStatus.Ready, (await ProfileNamedAsync(options.Goldcard.NameOf(0)))!.Status);
    }

    [Fact]
    public async Task Local_time_meters_get_a_connection_profile_with_the_zone()
    {
        ConnectorDevSeedOptions options = LocalTimeOptions();
        await ArrangeCopyAsync(options);

        await Seeder(options).StartAsync(CancellationToken.None);

        ConnectionProfileId?[] ids = await ConnectionsOfAsync(options);
        Assert.Equal((null, null), (ids[0], ids[3]));
        Assert.Equal(ids[1], ids[2]);
        ConnectionProfile connection = await ConnectionProfileAsync(ids[1]!);
        Assert.Equal((options.LocalTime.ConnectionProfileName, "Asia/Tehran", false), (connection.Name.Value, connection.ClockTimeZone?.Value, connection.IsDefault));
        Assert.Equal(DeviceProfileStatus.Ready, (await ProfileNamedAsync(NameOf(options, 1)))!.Status);
    }

    // Once: what someone changes later stays.
    [Fact]
    public async Task Local_time_connection_profile_is_given_once()
    {
        ConnectorDevSeedOptions options = LocalTimeOptions();
        await ArrangeCopyAsync(options);
        await Seeder(options).StartAsync(CancellationToken.None);
        await EditAsync(async (_, profiles) => (await profiles.GetByDeviceAsync(DeviceOf(NameOf(options, 1))))!.UseConnectionProfile(null));

        await Seeder(options).StartAsync(CancellationToken.None);

        ConnectionProfileId?[] ids = await ConnectionsOfAsync(options);
        Assert.Null(ids[1]);
        Assert.NotNull(ids[2]);
    }

    [Theory]
    [InlineData("TimeZone", "No/Where")]
    [InlineData("FirstSerial", "10000004")]
    [InlineData("FirstSerial", "10000000")]
    public void Bad_local_time_seed_value_is_refused_naming_the_key(string key, string value)
    {
        ConnectorDevSeedOptions options = LocalTimeOptions();
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [key] = value }).Build().Bind(options.LocalTime);

        ValidateOptionsResult result = new ConnectorDevSeedOptionsValidator(TestStandards.Registry).Validate(null, options);

        Assert.StartsWith($"Sergin:Connector:DevSeed:LocalTime:{key}", Assert.Single(result.Failures!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Count_0_seeds_none()
    {
        (ConnectorDevSeedOptions options, Guid dcuModel, Guid meterModel) = await ArrangeGoldcardAsync();
        options.Goldcard.Count = 0;

        await Seeder(options).StartAsync(CancellationToken.None);

        Assert.Single(await ProfilesNamedAsync(options.NamePrefix));
        Assert.Null(await ModelProfileAsync(dcuModel));
        Assert.Null(await ModelProfileAsync(meterModel));
        Assert.Null(await ProfileNamedAsync(options.Goldcard.NameOf(0)));
    }

    [Theory]
    [InlineData("Password", "")]
    [InlineData("Password", "pass\nword")]
    [InlineData("MetersPerGateway", "-1")]
    [InlineData("FirstNumber", "100000000")]
    [InlineData("FirstMeterNumber", "-1")]
    [InlineData("FirstMeterNumber", "9999999999999999")]
    [InlineData("DcuModelName", "")]
    [InlineData("MeterModelName", "")]
    public void Bad_goldcard_seed_value_is_refused_naming_the_key(string key, string value)
    {
        ConnectorDevSeedOptions options = GoldcardOptions();
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [key] = value }).Build().Bind(options.Goldcard);

        ValidateOptionsResult result = new ConnectorDevSeedOptionsValidator(TestStandards.Registry).Validate(null, options);

        string failure = Assert.Single(result.Failures!);
        Assert.StartsWith($"Sergin:Connector:DevSeed:Goldcard:{key}", failure, StringComparison.Ordinal);
    }

    [Fact]
    public void Seed_names_a_standard_that_is_not_loaded()
    {
        ValidateOptionsResult result = new ConnectorDevSeedOptionsValidator(new DeviceStandardRegistry([])).Validate(null, GoldcardOptions());

        Assert.Equal(
            [
                "Sergin:Connector:DevSeed needs the device standard 'fid2', which is not loaded.",
                "Sergin:Connector:DevSeed needs the device standard 'goldcard-dcu', which is not loaded.",
            ],
            result.Failures);
    }

    /// <summary>Four direct meters; the second and the third take local time.</summary>
    private static ConnectorDevSeedOptions LocalTimeOptions()
    {
        ConnectorDevSeedOptions options = Options(UniquePrefix(), count: 4);
        options.LocalTime = new ConnectorDevSeedLocalTimeOptions
        {
            Count = 2,
            FirstSerial = options.FirstSerial + 1,
            ConnectionProfileName = $"{options.NamePrefix} local time",
        };

        return options;
    }

    private async Task<ConnectionProfileId?[]> ConnectionsOfAsync(ConnectorDevSeedOptions options)
    {
        var ids = new List<ConnectionProfileId?>();
        for (int index = 0; index < options.Count; index++)
        {
            ids.Add((await ProfileNamedAsync(NameOf(options, index)))!.ConnectionProfileId);
        }

        return [.. ids];
    }

    /// <summary>A Goldcard DCU with three meters, beside one direct FID2 meter, all unknown to the copy.</summary>
    private static ConnectorDevSeedOptions GoldcardOptions()
    {
        ConnectorDevSeedOptions options = Options(UniquePrefix(), count: 1);
        options.Goldcard = new ConnectorDevSeedGoldcardOptions
        {
            Count = 1,
            FirstNumber = (uint)RandomNumberGenerator.GetInt32(10_000_000, 90_000_000),
            FirstMeterNumber = 100_000_000_000 + (long)RandomNumberGenerator.GetInt32(70_000_000) * 1000,
            DcuModelName = $"{options.NamePrefix}-GC-DCU",
            MeterModelName = $"{options.NamePrefix}-GC-1P",
        };

        return options;
    }

    private async Task<(ConnectorDevSeedOptions Options, Guid DcuModel, Guid MeterModel)> ArrangeGoldcardAsync()
    {
        ConnectorDevSeedOptions options = GoldcardOptions();
        (Guid dcuModel, Guid meterModel) = await CopyGoldcardAsync(options);

        return (options, dcuModel, meterModel);
    }

    /// <summary>The copy rows dev-seed.sql writes for the Goldcard DCU and its meters.</summary>
    private async Task<(Guid DcuModel, Guid MeterModel)> CopyGoldcardAsync(ConnectorDevSeedOptions options)
    {
        var dcuModel = Guid.CreateVersion7();
        var meterModel = Guid.CreateVersion7();
        await ExecuteAsync(
            """
            INSERT INTO dc.manufacturer(manufacturer_id, name, source_occurred_at_utc) VALUES (@manufacturer, 'Seed test', now());
            INSERT INTO dc.device_model(device_model_id, name, manufacturer_id, kind, source_occurred_at_utc)
            VALUES (@dcu, @dcuName, @manufacturer, 'gateway', now()), (@meter, @meterName, @manufacturer, 'meter', now());
            """,
            ("manufacturer", Guid.CreateVersion7()),
            ("dcu", dcuModel),
            ("dcuName", options.Goldcard.DcuModelName),
            ("meter", meterModel),
            ("meterName", options.Goldcard.MeterModelName));
        await CopyDeviceAsync(options.Goldcard.NameOf(0), dcuModel);
        foreach (string number in options.Goldcard.MeterNumbersOf(0))
        {
            await CopyDeviceAsync(number, meterModel);
        }

        return (dcuModel, meterModel);
    }

    private static DeviceReference DeviceOf(string name) => new(ConnectorDevSeedOptions.DeviceIdOf(name));

    private async Task EditAsync(Func<IDeviceModelProfileRepository, IDeviceProfileRepository, Task> edit)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        await edit(
            scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>(),
            scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>());
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private async Task<DeviceModelProfile?> ModelProfileAsync(Guid model)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().GetByModelAsync(new DeviceModelReference(model));
    }

    private async Task<ConnectionProfile> ConnectionProfileAsync(ConnectionProfileId id)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return (await scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>().GetAsync(id))!;
    }

    private async Task<(string? Name, DeviceProfileStatus Status)> NameAndStatusAsync(string name)
    {
        DeviceProfile profile = (await ProfileNamedAsync(name))!;

        return (profile.LogicalDeviceName?.Value, profile.Status);
    }

    /// <summary>The row version of everything the Goldcard seed writes: a write changes it.</summary>
    private async Task<IReadOnlyList<string>> GoldcardRowVersionsAsync(ConnectorDevSeedOptions options, params Guid[] models)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return
        [
            .. await Dapper.SqlMapper.QueryAsync<string>(
                connection,
                """
                SELECT 'connection ' || row_version FROM dc.connection_profile WHERE deleted_at_utc IS NULL AND name = 'Goldcard LLS'
                UNION ALL
                SELECT 'model ' || device_model_id || ' ' || row_version FROM dc.device_model_profile
                WHERE deleted_at_utc IS NULL AND device_model_id = ANY(@Models)
                UNION ALL
                SELECT logical_device_name || ' ' || row_version FROM dc.device_profile
                WHERE deleted_at_utc IS NULL AND logical_device_name = ANY(@Names)
                ORDER BY 1;
                """,
                new { Models = models, Names = options.Goldcard.MeterNumbersOf(0).Prepend(options.Goldcard.NameOf(0)).ToArray() }),
        ];
    }

    /// <summary>A gateway with <paramref name="meters"/> meters behind it, beside one direct meter, all unknown to the copy.</summary>
    private static ConnectorDevSeedOptions GatewayOptions(int meters)
    {
        ConnectorDevSeedOptions options = Options(UniquePrefix(), count: 1);
        options.Gateways = new ConnectorDevSeedGatewayOptions
        {
            Count = 1,
            NamePrefix = UniquePrefix(),
            MetersPerGateway = meters,
        };

        return options;
    }

    /// <summary><see cref="GatewayOptions"/> with the copy rows dev-seed.sql writes for them.</summary>
    private async Task<ConnectorDevSeedOptions> ArrangeGatewayAsync(int meters)
    {
        ConnectorDevSeedOptions options = GatewayOptions(meters);
        Guid meterModel = (await ArrangeCopyAsync(options))[0];
        var gatewayModel = Guid.CreateVersion7();
        string gatewayModelName = $"{options.NamePrefix}-DCU";
        options.ModelNames = [.. options.ModelNames!, gatewayModelName];
        await ExecuteAsync(
            """
            INSERT INTO dc.device_model(device_model_id, name, manufacturer_id, kind, source_occurred_at_utc)
            SELECT @id, @name, manufacturer_id, 'gateway', now() FROM dc.device_model WHERE device_model_id = @meter;
            """,
            ("id", gatewayModel), ("name", gatewayModelName), ("meter", meterModel));
        await CopyDeviceAsync(options.Gateways.NameOf(0), gatewayModel);
        foreach (uint serial in options.Gateways.MeterSerialsOf(0))
        {
            await CopyDeviceAsync(options.NameOf(serial), meterModel);
        }

        return options;
    }

    private Task CopyDeviceAsync(string name, Guid model) => ExecuteAsync(
        "INSERT INTO dc.device(device_id, device_id_text, device_model_id, source_occurred_at_utc) VALUES (@id, @name, @model, now());",
        ("id", ConnectorDevSeedOptions.DeviceIdOf(name)), ("name", name), ("model", model));

    private async Task<DeviceProfile?> ProfileNamedAsync(string name)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>()
            .GetByDeviceAsync(new DeviceReference(ConnectorDevSeedOptions.DeviceIdOf(name)));
    }

    /// <summary>The row version of every seeded profile: a write changes it.</summary>
    private async Task<IReadOnlyList<string>> RowVersionsAsync(ConnectorDevSeedOptions options)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return
        [
            .. await Dapper.SqlMapper.QueryAsync<string>(
                connection,
                """
                SELECT logical_device_name || ' ' || row_version FROM dc.device_profile
                WHERE deleted_at_utc IS NULL AND (starts_with(logical_device_name, @Meters) OR starts_with(logical_device_name, @Gateways))
                ORDER BY 1;
                """,
                new { Meters = options.NamePrefix, Gateways = options.Gateways.NamePrefix }),
        ];
    }

    private ConnectorDevSeeder Seeder(ConnectorDevSeedOptions options) => new(
        factory.Services.GetRequiredService<IServiceScopeFactory>(),
        TestStandards.Registry,
        Microsoft.Extensions.Options.Options.Create(options),
        NullLogger<ConnectorDevSeeder>.Instance);

    private static ConnectorDevSeedOptions Options(string prefix, int count) => new()
    {
        Count = count,
        NamePrefix = prefix,
        FirstSerial = 10_000_001,
        ClientSystemTitle = "SRGHES01",
        EncryptionKeyHex = EncryptionKeyHex,
        AuthenticationKeyHex = AuthenticationKeyHex,
        MasterKeyHex = MasterKeyHex,
        ModelNames = [],
    };

    private static string NameOf(ConnectorDevSeedOptions options, int index) => $"{options.NamePrefix}{options.FirstSerial + (uint)index:D8}";

    /// <summary>
    /// The copy rows dev-seed.sql writes, for this test only: a manufacturer, two models with names of their own (set as the
    /// options' <see cref="ConnectorDevSeedOptions.ModelNames"/>) and a device per seeded name, round-robin over the models.
    /// </summary>
    private async Task<IReadOnlyList<Guid>> ArrangeCopyAsync(ConnectorDevSeedOptions options)
    {
        var manufacturer = Guid.CreateVersion7();
        Guid[] models = [Guid.CreateVersion7(), Guid.CreateVersion7()];
        string[] names = [$"{options.NamePrefix}-1P", $"{options.NamePrefix}-3P"];
        options.ModelNames = names;

        await ExecuteAsync(
            "INSERT INTO dc.manufacturer(manufacturer_id, name, source_occurred_at_utc) VALUES (@id, 'Seed test', now());",
            ("id", manufacturer));
        for (int index = 0; index < models.Length; index++)
        {
            await ExecuteAsync(
                "INSERT INTO dc.device_model(device_model_id, name, manufacturer_id, source_occurred_at_utc) VALUES (@id, @name, @manufacturer, now());",
                ("id", models[index]), ("name", names[index]), ("manufacturer", manufacturer));
        }

        for (int index = 0; index < options.Count; index++)
        {
            await CopyDeviceAsync(NameOf(options, index), models[index % models.Length]);
        }

        return models;
    }

    private async Task<long> ModelProfileCountAsync(IReadOnlyList<Guid> models)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM dc.device_model_profile WHERE deleted_at_utc IS NULL AND device_model_id = ANY(@models);";
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "models";
        parameter.Value = models.ToArray();
        command.Parameters.Add(parameter);
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();

        // Every statement is a literal in this class; the values go in as parameters.
#pragma warning disable CA2100
        command.CommandText = sql;
#pragma warning restore CA2100
        foreach ((string name, object value) in parameters)
        {
            DbParameter parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        await command.ExecuteNonQueryAsync();
    }

    // A manufacturer flag no other test uses, so the names this test seeds are its own.
    private static string UniquePrefix()
    {
        Span<char> flag = stackalloc char[3];
        flag[0] = 'Q';
        flag[1] = (char)('A' + RandomNumberGenerator.GetInt32(26));
        flag[2] = (char)('A' + RandomNumberGenerator.GetInt32(26));
        return $"{flag}{RandomNumberGenerator.GetInt32(256):D3}07";
    }

    private async Task<IReadOnlyList<(Guid Id, string Name)>> ProfilesNamedAsync(string prefix)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, logical_device_name FROM dc.device_profile
            WHERE deleted_at_utc IS NULL AND starts_with(logical_device_name, @prefix);
            """;
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "prefix";
        parameter.Value = prefix;
        command.Parameters.Add(parameter);

        var rows = new List<(Guid, string)>();
        await using DbDataReader reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            rows.Add((reader.GetGuid(0), reader.GetString(1)));
        }

        return rows;
    }

    private async Task<bool> HasLiveDefaultAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM dc.connection_profile WHERE is_default AND deleted_at_utc IS NULL;";
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) == 1;
    }
}
