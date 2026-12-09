using System.Data.Common;
using System.Security.Cryptography;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Application;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// A device profile's keys are stored protected by Data Protection (purpose <c>Sergin.Connector.MeterKeys</c>, key ring in
/// <c>cn.data_protection_keys</c>) and read back in clear through EF; a profile is Ready only with a name and all three keys;
/// and a key never prints.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceKeyProtectionTests(SerginWebApiFactory<Program> factory)
{
    // The Data Protection purpose keeps its original name through the meter-to-device rename: changing it makes every
    // stored key unreadable. DeviceKeyProtector is internal, so its constant is read by reflection.
    [Fact]
    public void Purpose_KeepsItsOriginalName_SoStoredKeysStayReadable()
    {
        Type protector = System.Reflection.Assembly.Load("Sergin.MeterMinder.Connector.Infrastructure.Data")
            .GetType("Sergin.MeterMinder.Connector.Infrastructure.Data.DeviceProfiles.DeviceKeyProtector", throwOnError: true)!;

        Assert.Equal("Sergin.Connector.MeterKeys", protector.GetField("Purpose")!.GetRawConstantValue());
    }

    [Fact]
    public async Task SetKeys_StoresProtectedBytes()
    {
        DeviceKey encryption = NewKey();
        DeviceProfileId id = await SaveProfileAsync(encryption, NewKey(), NewKey());

        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT encryption_key FROM cn.device_profile WHERE id = @id;";
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = id.Value;
        command.Parameters.Add(parameter);

        byte[] stored = Assert.IsType<byte[]>(await command.ExecuteScalarAsync());
        Assert.True(stored.Length > DeviceKey.Length);
        Assert.False(stored.AsSpan().IndexOf(encryption.Value) >= 0, "The stored column carries the key bytes in clear.");
    }

    [Fact]
    public async Task SetKeys_RoundTripsThroughAFreshContext()
    {
        DeviceKey encryption = NewKey();
        DeviceKey authentication = NewKey();
        DeviceKey master = NewKey();
        DeviceProfileId id = await SaveProfileAsync(encryption, authentication, master);

        using IServiceScope scope = factory.Services.CreateScope();
        DeviceProfile? loaded = await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetAsync(id);

        Assert.NotNull(loaded);
        Assert.Equal(encryption, loaded.EncryptionKey);
        Assert.Equal(authentication, loaded.AuthenticationKey);
        Assert.Equal(master, loaded.MasterKey);
    }

    [Fact]
    public void Status_IsReady_OnlyWithNameAndAllThreeKeys()
    {
        var name = new LogicalDeviceName("SRG0010710000001");
        var settings = new ConnectionProfileId(Guid.CreateVersion7());

        var unnamed = DeviceProfile.Open(new DeviceReference(Guid.CreateVersion7()), settings, name: null);
        unnamed.SetKeys(NewKey(), NewKey(), NewKey());
        Assert.Equal(DeviceProfileStatus.Pending, unnamed.Status);

        var named = DeviceProfile.Open(new DeviceReference(Guid.CreateVersion7()), settings, name);
        Assert.Equal(DeviceProfileStatus.Pending, named.Status);
        named.SetKeys(NewKey(), NewKey(), master: null);
        Assert.Equal(DeviceProfileStatus.Pending, named.Status);

        DeviceKey encryption = named.EncryptionKey!;
        named.SetKeys(encryption: null, authentication: null, NewKey());
        Assert.Equal(encryption, named.EncryptionKey);
        Assert.Equal(DeviceProfileStatus.Ready, named.Status);

        unnamed.Rename(name);
        Assert.Equal(DeviceProfileStatus.Ready, unnamed.Status);
        Assert.Equal(Fid2Standard.Derive(name), unnamed.SystemTitle);
    }

    [Fact]
    public void AKey_NeverPrintsItsBytes()
    {
        var key = new DeviceKey([0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB]);

        string printed = key.ToString();

        Assert.DoesNotContain("171", printed, StringComparison.Ordinal);
        Assert.DoesNotContain("AB", printed, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Byte", printed, StringComparison.Ordinal);
    }

    private static DeviceKey NewKey() => new(RandomNumberGenerator.GetBytes(DeviceKey.Length));

    private async Task<DeviceProfileId> SaveProfileAsync(DeviceKey encryption, DeviceKey authentication, DeviceKey master)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<CreateConnectionProfileCommandResponse> settings = await dispatcher.SendAsync(new CreateConnectionProfileCommand(
            new ConnectionProfileName($"profile-{Guid.CreateVersion7()}"), new ClientSap(1), new ClientSystemTitle("SRG00001"),
            new SecurityPolicy(3), new TimeoutSeconds(30), new MaxPduSize(1024), IsDefault: false));
        Assert.False(settings.IsError, settings.IsError ? settings.FirstError.Description : string.Empty);

        var profile = DeviceProfile.Open(
            new DeviceReference(Guid.CreateVersion7()), new ConnectionProfileId(settings.Value.Id), name: null);
        profile.SetKeys(encryption, authentication, master);

        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();

        return profile.Id;
    }
}
