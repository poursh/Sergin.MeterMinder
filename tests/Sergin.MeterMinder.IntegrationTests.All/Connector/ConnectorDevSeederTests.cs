using System.Data.Common;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.Dlms;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// The Development seed the Connector host runs before the listener: Ready profiles for the simulator's range of names, on the
/// live default connection profile (created as "FID2 development" when there is none), and nothing more on a second run.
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
    };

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
