using System.Data.Common;
using System.Security.Cryptography;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Application;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.Create;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// A meter profile's keys are stored protected by Data Protection (purpose <c>Sergin.Connector.MeterKeys</c>, key ring in
/// <c>cn.data_protection_keys</c>) and read back in clear through EF; a profile is Ready only with a name and all three keys;
/// and a key never prints.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class MeterKeyProtectionTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task SetKeys_StoresProtectedBytes()
    {
        MeterKey encryption = NewKey();
        MeterProfileId id = await SaveProfileAsync(encryption, NewKey(), NewKey());

        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT encryption_key FROM cn.meter_profile WHERE id = @id;";
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = id.Value;
        command.Parameters.Add(parameter);

        byte[] stored = Assert.IsType<byte[]>(await command.ExecuteScalarAsync());
        Assert.True(stored.Length > MeterKey.Length);
        Assert.False(stored.AsSpan().IndexOf(encryption.Value) >= 0, "The stored column carries the key bytes in clear.");
    }

    [Fact]
    public async Task SetKeys_RoundTripsThroughAFreshContext()
    {
        MeterKey encryption = NewKey();
        MeterKey authentication = NewKey();
        MeterKey master = NewKey();
        MeterProfileId id = await SaveProfileAsync(encryption, authentication, master);

        using IServiceScope scope = factory.Services.CreateScope();
        MeterProfile? loaded = await scope.ServiceProvider.GetRequiredService<IMeterProfileRepository>().GetAsync(id);

        Assert.NotNull(loaded);
        Assert.Equal(encryption, loaded.EncryptionKey);
        Assert.Equal(authentication, loaded.AuthenticationKey);
        Assert.Equal(master, loaded.MasterKey);
    }

    [Fact]
    public void Status_IsReady_OnlyWithNameAndAllThreeKeys()
    {
        var name = new LogicalDeviceName("SRG0010710000001");
        var settings = new ConnectionSettingsId(Guid.CreateVersion7());

        var unnamed = MeterProfile.Open(new DeviceReference(Guid.CreateVersion7()), settings, name: null);
        unnamed.SetKeys(NewKey(), NewKey(), NewKey());
        Assert.Equal(MeterProfileStatus.Pending, unnamed.Status);

        var named = MeterProfile.Open(new DeviceReference(Guid.CreateVersion7()), settings, name);
        Assert.Equal(MeterProfileStatus.Pending, named.Status);
        named.SetKeys(NewKey(), NewKey(), master: null);
        Assert.Equal(MeterProfileStatus.Pending, named.Status);

        MeterKey encryption = named.EncryptionKey!;
        named.SetKeys(encryption: null, authentication: null, NewKey());
        Assert.Equal(encryption, named.EncryptionKey);
        Assert.Equal(MeterProfileStatus.Ready, named.Status);

        unnamed.Rename(name);
        Assert.Equal(MeterProfileStatus.Ready, unnamed.Status);
        Assert.Equal(SystemTitle.From(name), unnamed.SystemTitle);
    }

    [Fact]
    public void AKey_NeverPrintsItsBytes()
    {
        var key = new MeterKey([0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB]);

        string printed = key.ToString();

        Assert.DoesNotContain("171", printed, StringComparison.Ordinal);
        Assert.DoesNotContain("AB", printed, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Byte", printed, StringComparison.Ordinal);
    }

    private static MeterKey NewKey() => new(RandomNumberGenerator.GetBytes(MeterKey.Length));

    private async Task<MeterProfileId> SaveProfileAsync(MeterKey encryption, MeterKey authentication, MeterKey master)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<CreateConnectionSettingsCommandResponse> settings = await dispatcher.SendAsync(new CreateConnectionSettingsCommand(
            new ConnectionSettingsName($"settings-{Guid.CreateVersion7()}"), new ClientSap(1), new ClientSystemTitle("SRG00001"),
            new SecurityPolicy(3), new TimeoutSeconds(30), new MaxPduSize(1024), IsDefault: false));
        Assert.False(settings.IsError, settings.IsError ? settings.FirstError.Description : string.Empty);

        var profile = MeterProfile.Open(
            new DeviceReference(Guid.CreateVersion7()), new ConnectionSettingsId(settings.Value.Id), name: null);
        profile.SetKeys(encryption, authentication, master);

        scope.ServiceProvider.GetRequiredService<IMeterProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();

        return profile.Id;
    }
}
