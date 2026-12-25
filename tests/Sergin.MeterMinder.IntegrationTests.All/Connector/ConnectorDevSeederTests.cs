using System.Data.Common;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Infrastructure.Dlms;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// The Development seed the Connector host runs before the listener: FID2 model profiles holding the test keys as defaults
/// for the simulator's models (found in the copy of DeviceManagement's names), Ready profiles for the simulator's range of
/// names that inherit those keys (or, for a device the copy does not know, hold them), the live default connection profile
/// (created as "FID2 development" when there is none), and nothing more on a second run.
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
            FROM cn.device_profile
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
            Assert.Equal(DeviceStandardCode.Fid2, modelProfile.Standard);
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
            "UPDATE cn.device_profile SET highest_push_counter = 7 WHERE starts_with(logical_device_name, @prefix);",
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
        await ExecuteAsync("UPDATE cn.device_profile SET highest_push_counter = 9 WHERE id = @id;", ("id", id));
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
            await scope.ServiceProvider.GetRequiredService<Sergin.MeterMinder.Connector.Application.IConnectorUnitOfWork>().SaveChangesAsync();
        }

        await ExecuteAsync("UPDATE cn.device_profile SET highest_push_counter = 11 WHERE id = @id;", ("id", id));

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
            "UPDATE cn.device_profile SET gateway_physical_address = '\\x0A01' WHERE logical_device_name = @name;", ("name", names[0]));

        // Registered again, so with no address; and the address it would get is another meter's now.
        await ExecuteAsync(
            """
            UPDATE cn.device_profile SET gateway_physical_address = NULL, gateway_network_id = NULL WHERE logical_device_name = @cleared;
            UPDATE cn.device_profile SET gateway_physical_address = '\x00989A6A' WHERE logical_device_name = @taker;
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
            UPDATE cn.device_profile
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
            INSERT INTO cn.device_model(device_model_id, name, manufacturer_id, kind, source_occurred_at_utc)
            SELECT @id, @name, manufacturer_id, 'gateway', now() FROM cn.device_model WHERE device_model_id = @meter;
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
        "INSERT INTO cn.device(device_id, device_id_text, device_model_id, source_occurred_at_utc) VALUES (@id, @name, @model, now());",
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
                SELECT logical_device_name || ' ' || row_version FROM cn.device_profile
                WHERE deleted_at_utc IS NULL AND (starts_with(logical_device_name, @Meters) OR starts_with(logical_device_name, @Gateways))
                ORDER BY 1;
                """,
                new { Meters = options.NamePrefix, Gateways = options.Gateways.NamePrefix }),
        ];
    }

    private ConnectorDevSeeder Seeder(ConnectorDevSeedOptions options) => new(
        factory.Services.GetRequiredService<IServiceScopeFactory>(),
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
            "INSERT INTO cn.manufacturer(manufacturer_id, name, source_occurred_at_utc) VALUES (@id, 'Seed test', now());",
            ("id", manufacturer));
        for (int index = 0; index < models.Length; index++)
        {
            await ExecuteAsync(
                "INSERT INTO cn.device_model(device_model_id, name, manufacturer_id, source_occurred_at_utc) VALUES (@id, @name, @manufacturer, now());",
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
        command.CommandText = "SELECT count(*) FROM cn.device_model_profile WHERE deleted_at_utc IS NULL AND device_model_id = ANY(@models);";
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
            SELECT id, logical_device_name FROM cn.device_profile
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
        command.CommandText = "SELECT count(*) FROM cn.connection_profile WHERE is_default AND deleted_at_utc IS NULL;";
        return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) == 1;
    }
}
