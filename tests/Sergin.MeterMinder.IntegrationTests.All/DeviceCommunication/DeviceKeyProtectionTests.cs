using System.Data.Common;
using System.Security.Cryptography;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// A device profile's keys are stored protected by Data Protection (purpose <c>Sergin.DeviceCommunication.MeterKeys</c>, key ring in
/// <c>dc.data_protection_keys</c>) and read back in clear through EF; a profile is Ready only with a name and all three keys;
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
        Type protector = System.Reflection.Assembly.Load("Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data")
            .GetType("Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceProfiles.DeviceKeyProtector", throwOnError: true)!;

        Assert.Equal("Sergin.DeviceCommunication.MeterKeys", protector.GetField("Purpose")!.GetRawConstantValue());
    }

    [Fact]
    public async Task SetKeys_StoresProtectedBytes()
    {
        DeviceKey encryption = NewKey();
        DeviceProfileId id = await SaveProfileAsync(encryption, NewKey(), NewKey());

        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT encryption_key FROM dc.device_profile WHERE id = @id;";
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
    public void AKey_NeverPrintsItsBytes()
    {
        var key = new DeviceKey([0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB]);

        string printed = key.ToString();

        Assert.DoesNotContain("171", printed, StringComparison.Ordinal);
        Assert.DoesNotContain("AB", printed, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Byte", printed, StringComparison.Ordinal);
    }

    [Fact]
    public void Password_accepts_1_and_32_and_refuses_0_33_and_non_ascii()
    {
        string longest = new('~', DevicePassword.MaxLength);

        Assert.Equal(32, DevicePassword.MaxLength);
        Assert.Equal(" ", new DevicePassword(" ").Value);
        Assert.Equal(longest, new DevicePassword(longest).Value);
        Assert.Equal(new DevicePassword("12345678"), new DevicePassword("12345678"));
        Assert.NotEqual(new DevicePassword("secret"), new DevicePassword("Secret"));
        Assert.False(DevicePassword.IsValid(null));

        foreach (string refused in new[] { string.Empty, longest + "~", "pässword", "pass\tword", "pass\u007Fword" })
        {
            Assert.False(DevicePassword.IsValid(refused));
            ArgumentException error = Assert.Throws<ArgumentException>(() => new DevicePassword(refused));
            Assert.True(refused.Length == 0 || !error.ToString().Contains(refused, StringComparison.Ordinal), "The error carries the password.");
        }
    }

    [Fact]
    public void Password_never_prints()
    {
        var password = new DevicePassword("s3cret-Pa55");

        Assert.Equal("DevicePassword { Value = [hidden] }", password.ToString());
        Assert.DoesNotContain("s3cret", $"{password}", StringComparison.OrdinalIgnoreCase);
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

        var profile = DeviceProfile.Open(new DeviceReference(Guid.CreateVersion7()), deviceModelId: null, name: null);
        profile.UseConnectionProfile(new ConnectionProfileId(settings.Value.Id));
        profile.SetKeys(encryption, authentication, master, model: null);

        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

        return profile.Id;
    }
}
