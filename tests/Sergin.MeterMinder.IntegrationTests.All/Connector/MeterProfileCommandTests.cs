using System.Data.Common;
using System.Reflection;
using ErrorOr;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Application;
using Sergin.MeterMinder.Connector.Application.Configurations.MeterProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.AddModelDefault;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.Create;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetOne;
using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.OpenMissing;
using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.SetKeys;
using Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.Update;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// The meter profile's own slices through <see cref="ISerginDispatcher"/>: Set keys needs its own permission, keeps a key
/// left blank and refuses one that is not 32 hex digits; a name another live profile holds is refused; the detail response
/// carries no key; a device of a model with a model default opens on that model's settings; and Open missing profiles opens
/// one Pending profile per device that has none, once.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class MeterProfileCommandTests(SerginWebApiFactory<Program> factory)
{
    private const string KeyA = "000102030405060708090A0B0C0D0E0F";
    private const string KeyB = "101112131415161718191A1B1C1D1E1F";
    private const string KeyC = "202122232425262728292A2B2C2D2E2F";
    private const string KeyD = "303132333435363738393A3B3C3D3E3F";

    private static readonly TimeSpan deliveryTimeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task SetKeys_WithoutTheKeysPermission_IsForbidden()
    {
        Guid profile = await OpenProfileAsync();
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller updater = await tree.CreateGrantedCallerAsync(
            AuthorizationScope.RootId, MeterProfilePermissions.Read.Permission, MeterProfilePermissions.Update.Permission);

        ErrorOr<SetMeterKeysCommandResponse> sent =
            await tree.TrySendAsync(new SetMeterKeysCommand(new MeterProfileId(profile), KeyA, KeyB, KeyC), updater);

        Assert.True(sent.IsError);
        Assert.Equal(ErrorType.Forbidden, sent.FirstError.Type);
        MeterProfile stored = await LoadAsync(profile);
        Assert.Null(stored.EncryptionKey);
    }

    [Fact]
    public async Task SetKeys_ABlankField_KeepsTheStoredKey()
    {
        Guid profile = await OpenProfileAsync();
        await SetKeysAsync(profile, KeyA, KeyB, KeyC);

        await SetKeysAsync(profile, KeyD, string.Empty, null);

        MeterProfile stored = await LoadAsync(profile);
        Assert.Equal(Convert.FromHexString(KeyD), stored.EncryptionKey!.Value);
        Assert.Equal(Convert.FromHexString(KeyB), stored.AuthenticationKey!.Value);
        Assert.Equal(Convert.FromHexString(KeyC), stored.MasterKey!.Value);
    }

    // A meter given new keys restarts its invocation counter, so the counter it was known by no longer applies.
    [Fact]
    public async Task SetKeys_ChangingAKey_ResetsTheHighestPushCounter()
    {
        Guid profile = await OpenProfileAsync();
        await SetKeysAsync(profile, KeyA, KeyB, KeyC);
        await ExecuteAsync("UPDATE cn.meter_profile SET highest_push_counter = 42 WHERE id = @id;", ("id", profile));
        Assert.Equal(42u, (await LoadAsync(profile)).HighestPushCounter);

        await SetKeysAsync(profile, null, KeyD, null);

        Assert.Null((await LoadAsync(profile)).HighestPushCounter);
    }

    [Fact]
    public async Task SetKeys_BlankFields_KeepTheCounter()
    {
        Guid profile = await OpenProfileAsync();
        await SetKeysAsync(profile, KeyA, KeyB, KeyC);
        await ExecuteAsync("UPDATE cn.meter_profile SET highest_push_counter = 42 WHERE id = @id;", ("id", profile));

        await SetKeysAsync(profile, string.Empty, null, KeyD);
        await SetKeysAsync(profile, KeyA, KeyB, null);

        Assert.Equal(42u, (await LoadAsync(profile)).HighestPushCounter);
    }

    [Fact]
    public async Task SetKeys_NotThirtyTwoHex_IsAValidationError()
    {
        Guid profile = await OpenProfileAsync();
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        foreach (string key in new[] { "ABC", KeyA + "00", "G00102030405060708090A0B0C0D0E0F" })
        {
            ErrorOr<Versioned<SetMeterKeysCommandResponse>> sent = await dispatcher.SendVersionedAsync(
                new SetMeterKeysCommand(new MeterProfileId(profile), key, null, null), await VersionOfAsync(dispatcher, profile));

            Assert.True(sent.IsError, key);
            Error error = Assert.Single(sent.Errors);
            Assert.Equal(ErrorType.Validation, error.Type);
            Assert.Equal(nameof(SetMeterKeysCommand.EncryptionKeyHex), error.Code);
        }

        Assert.Null((await LoadAsync(profile)).EncryptionKey);
    }

    [Fact]
    public async Task Rename_ATakenName_IsAValidationError()
    {
        string name = UniqueFid2Name();
        Guid settings = await DefaultSettingsIdAsync();
        await OpenProfileAsync(new LogicalDeviceName(name));
        Guid other = await OpenProfileAsync();
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        ErrorOr<Versioned<UpdateMeterProfileCommandResponse>> sent = await dispatcher.SendVersionedAsync(
            new UpdateMeterProfileCommand(new MeterProfileId(other), new LogicalDeviceName(name), new ConnectionSettingsId(settings)),
            await VersionOfAsync(dispatcher, other));

        Assert.True(sent.IsError);
        Error error = Assert.Single(sent.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(UpdateMeterProfileCommand.LogicalDeviceName), error.Code);
        Assert.Null((await LoadAsync(other)).LogicalDeviceName);
    }

    [Fact]
    public async Task Update_NameAndSettings_AreSaved()
    {
        string name = UniqueFid2Name();
        Guid profile = await OpenProfileAsync();
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Guid settings = await CreateSettingsAsync(dispatcher, isDefault: false);

        ErrorOr<Versioned<UpdateMeterProfileCommandResponse>> sent = await dispatcher.SendVersionedAsync(
            new UpdateMeterProfileCommand(new MeterProfileId(profile), new LogicalDeviceName(name), new ConnectionSettingsId(settings)),
            await VersionOfAsync(dispatcher, profile));
        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);

        ErrorOr<MeterProfileQueryResponse> loaded = await dispatcher.SendAsync(new GetMeterProfileByIdQueryCommand(new MeterProfileId(profile)));
        Assert.False(loaded.IsError, loaded.IsError ? loaded.FirstError.Description : string.Empty);
        Assert.Equal(name, loaded.Value.LogicalDeviceName);
        Assert.Equal(Convert.ToHexString(SystemTitle.From(new LogicalDeviceName(name)).Value), loaded.Value.SystemTitleHex);
        Assert.Equal(settings, loaded.Value.ConnectionSettingsId);
        Assert.Equal(nameof(MeterProfileStatus.Pending), loaded.Value.Status);
    }

    [Fact]
    public async Task GetOne_NeverCarriesKeyBytes()
    {
        PropertyInfo[] leaking =
        [
            .. typeof(MeterProfileQueryResponse).GetProperties()
                .Where(property => property.PropertyType == typeof(byte[])
                    || property.PropertyType == typeof(MeterKey)
                    || property.PropertyType == typeof(string) && property.Name.Contains("Key", StringComparison.OrdinalIgnoreCase)),
        ];
        Assert.Empty(leaking);

        Guid profile = await OpenProfileAsync(new LogicalDeviceName(UniqueFid2Name()));
        await SetKeysAsync(profile, KeyA, null, KeyC);
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        ErrorOr<MeterProfileQueryResponse> loaded = await dispatcher.SendAsync(new GetMeterProfileByIdQueryCommand(new MeterProfileId(profile)));

        Assert.False(loaded.IsError, loaded.IsError ? loaded.FirstError.Description : string.Empty);
        Assert.True(loaded.Value.EncryptionKeySet);
        Assert.False(loaded.Value.AuthenticationKeySet);
        Assert.True(loaded.Value.MasterKeySet);
        Assert.DoesNotContain(KeyA, loaded.Value.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DeviceCreated_ForAMappedModel_UsesThatModelsSettings()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await CreateSettingsAsync(dispatcher, isDefault: true);
        Guid mapped = await CreateSettingsAsync(dispatcher, isDefault: false);
        Guid model = await CreateModelAsync(dispatcher);

        ErrorOr<Versioned<ConnectionSettingsQueryResponse>> settings =
            await dispatcher.SendVersionedAsync(new GetConnectionSettingsByIdQueryCommand(new ConnectionSettingsId(mapped)));
        ErrorOr<Versioned<AddModelDefaultCommandResponse>> added = await dispatcher.SendVersionedAsync(
            new AddModelDefaultCommand(new ConnectionSettingsId(mapped), new DeviceModelReference(model)), settings.Value.Version);
        Assert.False(added.IsError, added.IsError ? added.FirstError.Code + ": " + added.FirstError.Description : string.Empty);

        Guid device = await CreateDeviceAsync(dispatcher, model, $"device-{Guid.CreateVersion7()}");

        MeterProfile profile = await WaitForLiveProfileAsync(device);
        Assert.Equal(mapped, profile.ConnectionSettingsId.Value);
    }

    [Fact]
    public async Task AddModelDefault_AModelAnotherRecordMaps_IsAValidationError()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Guid first = await CreateSettingsAsync(dispatcher, isDefault: false);
        Guid second = await CreateSettingsAsync(dispatcher, isDefault: false);
        var model = new DeviceModelReference(Guid.CreateVersion7());
        ErrorOr<Versioned<AddModelDefaultCommandResponse>> once = await AddModelDefaultAsync(dispatcher, first, model);
        Assert.False(once.IsError, once.IsError ? once.FirstError.Code + ": " + once.FirstError.Description : string.Empty);

        ErrorOr<Versioned<AddModelDefaultCommandResponse>> again = await AddModelDefaultAsync(dispatcher, second, model);

        Assert.True(again.IsError);
        Error error = Assert.Single(again.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(AddModelDefaultCommand.DeviceModelId), error.Code);
    }

    [Fact]
    public async Task OpenMissing_OpensOneProfilePerDeviceWithout_AndIsIdempotent()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await CreateSettingsAsync(dispatcher, isDefault: true);
        Guid model = await CreateModelAsync(dispatcher);

        // One device through DeviceManagement, whose profile its event opens; three more "from before the events",
        // written straight to dm so no event is raised: one plain, one deleted already (a tombstone), and one whose
        // profile was retired.
        Guid withEvent = await CreateDeviceAsync(dispatcher, model, $"device-{Guid.CreateVersion7()}");
        await WaitForLiveProfileAsync(withEvent);
        Guid plain = await InsertLegacyDeviceAsync(withEvent);
        Guid tombstoned = await InsertLegacyDeviceAsync(withEvent);
        Guid retired = await InsertLegacyDeviceAsync(withEvent);
        await TombstoneAsync(tombstoned);
        await RetireProfileAsync(await OpenProfileAsync(deviceId: retired));

        ErrorOr<OpenMissingMeterProfilesCommandResponse> first = await dispatcher.SendAsync(new OpenMissingMeterProfilesCommand());
        Assert.False(first.IsError, first.IsError ? first.FirstError.Description : string.Empty);
        Assert.True(first.Value.Opened >= 1);

        Assert.Equal((1, 1), await CountProfilesAsync(withEvent));
        Assert.Equal((1, 1), await CountProfilesAsync(plain));
        Assert.Equal((0, 0), await CountProfilesAsync(tombstoned));
        Assert.Equal((0, 1), await CountProfilesAsync(retired));
        Assert.Equal(MeterProfileStatus.Pending, (await LoadByDeviceAsync(plain)).Status);

        ErrorOr<OpenMissingMeterProfilesCommandResponse> second = await dispatcher.SendAsync(new OpenMissingMeterProfilesCommand());
        Assert.False(second.IsError, second.IsError ? second.FirstError.Description : string.Empty);
        Assert.Equal(0, second.Value.Opened);
        Assert.Equal((1, 1), await CountProfilesAsync(plain));
    }

    [Fact]
    public async Task OpenMissing_WhenAProfileIsOpenedMeanwhile_ReturnsARetryableError()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await CreateSettingsAsync(dispatcher, isDefault: true);
        Guid model = await CreateModelAsync(dispatcher);
        Guid withEvent = await CreateDeviceAsync(dispatcher, model, $"device-{Guid.CreateVersion7()}");
        await WaitForLiveProfileAsync(withEvent);
        Guid racing = await InsertLegacyDeviceAsync(withEvent);
        Guid other = await InsertLegacyDeviceAsync(withEvent);

        // The race, made certain: the run has found both devices without a profile, and while it resolves their settings
        // (after the check, before the save) a profile for one of them is opened elsewhere, as a DeviceCreated delivery would.
        using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            Type inner = services.Last(d => d.ServiceType == typeof(IConnectionSettingsRepository)).ImplementationType!;
            services.AddTransient<IConnectionSettingsRepository>(provider => new RacingSettingsRepository(
                (IConnectionSettingsRepository)ActivatorUtilities.CreateInstance(provider, inner),
                () => OpenProfileAsync(deviceId: racing)));
        }));
        using IServiceScope racingScope = host.Services.CreateScope();
        ISerginDispatcher racingDispatcher = racingScope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        ErrorOr<OpenMissingMeterProfilesCommandResponse> raced = await racingDispatcher.SendAsync(new OpenMissingMeterProfilesCommand());

        Assert.True(raced.IsError);
        Assert.Equal(ErrorType.Conflict, raced.FirstError.Type);
        Assert.Equal("MeterProfiles.OpenedMeanwhile", raced.FirstError.Code);
        Assert.Equal((1, 1), await CountProfilesAsync(racing));
        Assert.Equal((0, 0), await CountProfilesAsync(other));

        // Retryable: the next run opens what is still missing.
        ErrorOr<OpenMissingMeterProfilesCommandResponse> again = await dispatcher.SendAsync(new OpenMissingMeterProfilesCommand());
        Assert.False(again.IsError, again.IsError ? again.FirstError.Description : string.Empty);
        Assert.Equal((1, 1), await CountProfilesAsync(other));
        Assert.Equal((1, 1), await CountProfilesAsync(racing));
    }

    internal static string UniqueFid2Name()
        => $"SRG00107{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10_000_000, 100_000_000)}";

    /// <summary>A Pending profile written straight through the repository, on the current default (created if there is none).</summary>
    internal async Task<Guid> OpenProfileAsync(LogicalDeviceName? name = null, Guid? deviceId = null)
    {
        Guid settings = await DefaultSettingsIdAsync();
        using IServiceScope scope = factory.Services.CreateScope();
        var profile = MeterProfile.Open(new DeviceReference(deviceId ?? Guid.CreateVersion7()), new ConnectionSettingsId(settings), name);
        scope.ServiceProvider.GetRequiredService<IMeterProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();

        return profile.Id.Value;
    }

    internal async Task SetKeysAsync(Guid profile, string? encryption, string? authentication, string? master)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        ErrorOr<Versioned<SetMeterKeysCommandResponse>> sent = await dispatcher.SendVersionedAsync(
            new SetMeterKeysCommand(new MeterProfileId(profile), encryption, authentication, master), await VersionOfAsync(dispatcher, profile));

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
    }

    private async Task<Guid> DefaultSettingsIdAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ConnectionSettings? defaults = await scope.ServiceProvider.GetRequiredService<IConnectionSettingsRepository>().GetDefaultAsync();

        return defaults?.Id.Value ?? await CreateSettingsAsync(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>(), isDefault: true);
    }

    private static async Task<RowVersion> VersionOfAsync(ISerginDispatcher dispatcher, Guid profile)
    {
        ErrorOr<Versioned<MeterProfileQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetMeterProfileByIdQueryCommand(new MeterProfileId(profile)));
        Assert.False(loaded.IsError, loaded.IsError ? loaded.FirstError.Description : string.Empty);

        return loaded.Value.Version;
    }

    internal async Task<MeterProfile> LoadAsync(Guid profile)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IMeterProfileRepository>().GetAsync(new MeterProfileId(profile))
            ?? throw new InvalidOperationException($"Profile {profile} is not live.");
    }

    private async Task<MeterProfile> LoadByDeviceAsync(Guid deviceId)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IMeterProfileRepository>().GetByDeviceAsync(new DeviceReference(deviceId))
            ?? throw new InvalidOperationException($"Device {deviceId} has no live profile.");
    }

    private async Task RetireProfileAsync(Guid profile)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IMeterProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IMeterProfileRepository>();
        profiles.Remove((await profiles.GetAsync(new MeterProfileId(profile)))!);
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();
    }

    private async Task TombstoneAsync(Guid deviceId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IMeterProfileRepository>().MarkRetiredAsync(new DeviceReference(deviceId));
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();
    }

    private static async Task<ErrorOr<Versioned<AddModelDefaultCommandResponse>>> AddModelDefaultAsync(
        ISerginDispatcher dispatcher, Guid settings, DeviceModelReference model)
    {
        ErrorOr<Versioned<ConnectionSettingsQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetConnectionSettingsByIdQueryCommand(new ConnectionSettingsId(settings)));

        return await dispatcher.SendVersionedAsync(new AddModelDefaultCommand(new ConnectionSettingsId(settings), model), loaded.Value.Version);
    }

    /// <summary>A device row as one created before DeviceManagement raised events: no outbox row, so no profile opens.</summary>
    private async Task<Guid> InsertLegacyDeviceAsync(Guid likeDevice)
    {
        var id = Guid.CreateVersion7();
        await ExecuteAsync(
            """
            INSERT INTO dm.device (id, device_id, device_model_id, created_at_utc, created_by, row_version, scope_id, scope_path)
            SELECT @id, 'legacy-' || @id::text, device_model_id, now(), created_by, gen_random_uuid(), scope_id, scope_path
            FROM dm.device WHERE id = @like;
            """,
            ("id", id),
            ("like", likeDevice));

        return id;
    }

    private async Task ExecuteAsync(string sql, params (string Name, Guid Value)[] parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();

        // Every statement is a literal in this class; the ids go in as parameters.
#pragma warning disable CA2100
        command.CommandText = sql;
#pragma warning restore CA2100

        foreach ((string name, Guid value) in parameters)
        {
            DbParameter parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        await command.ExecuteNonQueryAsync();
    }

    private async Task<(int Live, int All)> CountProfilesAsync(Guid deviceId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT count(*) FILTER (WHERE deleted_at_utc IS NULL)::int, count(*)::int FROM cn.meter_profile WHERE device_id = @id;";
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = deviceId;
        command.Parameters.Add(parameter);

        await using DbDataReader reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return (reader.GetInt32(0), reader.GetInt32(1));
    }

    private async Task<MeterProfile> WaitForLiveProfileAsync(Guid deviceId)
    {
        IOutboxRelaySource dm = factory.Services.GetServices<IOutboxRelaySource>().Single(source => source.Schema == "dm");
        DateTime deadline = DateTime.UtcNow + deliveryTimeout;

        while (true)
        {
            await dm.RelayOnceAsync(CancellationToken.None);

            using (IServiceScope scope = factory.Services.CreateScope())
            {
                if (await scope.ServiceProvider.GetRequiredService<IMeterProfileRepository>().GetByDeviceAsync(new DeviceReference(deviceId)) is { } found)
                {
                    return found;
                }
            }

            Assert.True(DateTime.UtcNow < deadline, "The device event did not reach the Connector in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }
    }

    private static async Task<Guid> CreateSettingsAsync(ISerginDispatcher dispatcher, bool isDefault)
    {
        ErrorOr<CreateConnectionSettingsCommandResponse> created = await dispatcher.SendAsync(new CreateConnectionSettingsCommand(
            new ConnectionSettingsName($"settings-{Guid.CreateVersion7()}"), new ClientSap(1), new ClientSystemTitle("SRG00001"),
            new SecurityPolicy(3), new TimeoutSeconds(30), new MaxPduSize(1024), isDefault));

        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);
        return created.Value.Id;
    }

    private static async Task<Guid> CreateModelAsync(ISerginDispatcher dispatcher)
    {
        ErrorOr<CreateManufacturerCommandResponse> manufacturer = await dispatcher.SendAsync(
            new CreateManufacturerCommand(new ManufacturerName($"manufacturer-{Guid.CreateVersion7()}"), Address: null));
        Assert.False(manufacturer.IsError, manufacturer.IsError ? manufacturer.FirstError.Description : string.Empty);
        var manufacturerId = new ManufacturerId(manufacturer.Value.Id);

        ErrorOr<AddDeviceModelCommandResponse> model = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturerId.Value, new AddDeviceModelCommand(manufacturerId, new DeviceModelName($"model-{Guid.CreateVersion7()}")));
        Assert.False(model.IsError, model.IsError ? model.FirstError.Description : string.Empty);

        return model.Value.Id;
    }

    private static async Task<Guid> CreateDeviceAsync(ISerginDispatcher dispatcher, Guid model, string deviceId)
    {
        ErrorOr<CreateDeviceCommandResponse> created = await dispatcher.SendAsync(
            new CreateDeviceCommand(new DeviceId(deviceId), new DeviceModelInternalId(model)));
        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);

        return created.Value.Id;
    }

    /// <summary>Runs <c>race</c> once, the first time the handler asks for a model's settings, then answers as the real one.</summary>
    private sealed class RacingSettingsRepository(IConnectionSettingsRepository inner, Func<Task> race) : IConnectionSettingsRepository
    {
        private Func<Task>? pending = race;

        public async Task<ConnectionSettings?> GetForModelAsync(Guid deviceModelId, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref pending, null) is { } run)
            {
                await run();
            }

            return await inner.GetForModelAsync(deviceModelId, cancellationToken);
        }

        public Task<ConnectionSettings?> GetDefaultAsync(CancellationToken cancellationToken = default) => inner.GetDefaultAsync(cancellationToken);

        public Task<bool> IsTakenByOtherAsync(ConnectionSettingsName key, ConnectionSettingsId exceptId, CancellationToken cancellationToken = default)
            => inner.IsTakenByOtherAsync(key, exceptId, cancellationToken);

        public ValueTask<ConnectionSettings?> GetAsync(ConnectionSettingsId id, CancellationToken cancellationToken = default) => inner.GetAsync(id, cancellationToken);

        public Task<bool> ExistsAsync(ConnectionSettingsId id, CancellationToken cancellationToken = default) => inner.ExistsAsync(id, cancellationToken);

        public void Insert(ConnectionSettings aggregate) => inner.Insert(aggregate);

        public void Remove(ConnectionSettings aggregate) => inner.Remove(aggregate);

        public Task<bool> IsTakenAsync(ConnectionSettingsName key, CancellationToken cancellationToken = default) => inner.IsTakenAsync(key, cancellationToken);
    }
}
