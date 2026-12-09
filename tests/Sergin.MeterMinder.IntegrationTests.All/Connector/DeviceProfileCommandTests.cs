using System.Data.Common;
using System.Reflection;
using ErrorOr;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Application;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.AddModelDefault;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Sync;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.SetKeys;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Update;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;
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
using CnDevice = Sergin.MeterMinder.Connector.Domain.Devices.Device;
using CnDeviceModel = Sergin.MeterMinder.Connector.Domain.Devices.DeviceModel;
using SourceTime = Sergin.MeterMinder.Connector.Domain.Devices.SourceTime;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// The device profile's own slices through <see cref="ISerginDispatcher"/>: Set keys needs its own permission, keeps a key
/// left blank and refuses one that is not 32 hex digits; a name another live profile holds is refused; the detail response
/// carries no key; a device of a model with a model default opens on that model's settings; and Sync from Device Management
/// opens one Pending profile per device that has none, once, and fills the copy of DM's names without overwriting a newer row.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceProfileCommandTests(SerginWebApiFactory<Program> factory)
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
            AuthorizationScope.RootId, DeviceProfilePermissions.Read.Permission, DeviceProfilePermissions.Update.Permission);

        ErrorOr<SetDeviceKeysCommandResponse> sent =
            await tree.TrySendAsync(new SetDeviceKeysCommand(new DeviceProfileId(profile), KeyA, KeyB, KeyC), updater);

        Assert.True(sent.IsError);
        Assert.Equal(ErrorType.Forbidden, sent.FirstError.Type);
        DeviceProfile stored = await LoadAsync(profile);
        Assert.Null(stored.EncryptionKey);
    }

    [Fact]
    public async Task SetKeys_ABlankField_KeepsTheStoredKey()
    {
        Guid profile = await OpenProfileAsync();
        await SetKeysAsync(profile, KeyA, KeyB, KeyC);

        await SetKeysAsync(profile, KeyD, string.Empty, null);

        DeviceProfile stored = await LoadAsync(profile);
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
        await ExecuteAsync("UPDATE cn.device_profile SET highest_push_counter = 42 WHERE id = @id;", ("id", profile));
        Assert.Equal(42u, (await LoadAsync(profile)).HighestPushCounter);

        await SetKeysAsync(profile, null, KeyD, null);

        Assert.Null((await LoadAsync(profile)).HighestPushCounter);
    }

    [Fact]
    public async Task SetKeys_BlankFields_KeepTheCounter()
    {
        Guid profile = await OpenProfileAsync();
        await SetKeysAsync(profile, KeyA, KeyB, KeyC);
        await ExecuteAsync("UPDATE cn.device_profile SET highest_push_counter = 42 WHERE id = @id;", ("id", profile));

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
            ErrorOr<Versioned<SetDeviceKeysCommandResponse>> sent = await dispatcher.SendVersionedAsync(
                new SetDeviceKeysCommand(new DeviceProfileId(profile), key, null, null), await VersionOfAsync(dispatcher, profile));

            Assert.True(sent.IsError, key);
            Error error = Assert.Single(sent.Errors);
            Assert.Equal(ErrorType.Validation, error.Type);
            Assert.Equal(nameof(SetDeviceKeysCommand.EncryptionKeyHex), error.Code);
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

        ErrorOr<Versioned<UpdateDeviceProfileCommandResponse>> sent = await dispatcher.SendVersionedAsync(
            new UpdateDeviceProfileCommand(new DeviceProfileId(other), new LogicalDeviceName(name), new ConnectionProfileId(settings)),
            await VersionOfAsync(dispatcher, other));

        Assert.True(sent.IsError);
        Error error = Assert.Single(sent.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(UpdateDeviceProfileCommand.LogicalDeviceName), error.Code);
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

        ErrorOr<Versioned<UpdateDeviceProfileCommandResponse>> sent = await dispatcher.SendVersionedAsync(
            new UpdateDeviceProfileCommand(new DeviceProfileId(profile), new LogicalDeviceName(name), new ConnectionProfileId(settings)),
            await VersionOfAsync(dispatcher, profile));
        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);

        ErrorOr<DeviceProfileQueryResponse> loaded = await dispatcher.SendAsync(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(profile)));
        Assert.False(loaded.IsError, loaded.IsError ? loaded.FirstError.Description : string.Empty);
        Assert.Equal(name, loaded.Value.LogicalDeviceName);
        Assert.Equal(Convert.ToHexString(Fid2Standard.Derive(new LogicalDeviceName(name)).Value), loaded.Value.SystemTitleHex);
        Assert.Equal(settings, loaded.Value.ConnectionProfileId);
        Assert.Equal(nameof(DeviceProfileStatus.Pending), loaded.Value.Status);
    }

    [Fact]
    public async Task GetOne_NeverCarriesKeyBytes()
    {
        PropertyInfo[] leaking =
        [
            .. typeof(DeviceProfileQueryResponse).GetProperties()
                .Where(property => property.PropertyType == typeof(byte[])
                    || property.PropertyType == typeof(DeviceKey)
                    || property.PropertyType == typeof(string) && property.Name.Contains("Key", StringComparison.OrdinalIgnoreCase)),
        ];
        Assert.Empty(leaking);

        Guid profile = await OpenProfileAsync(new LogicalDeviceName(UniqueFid2Name()));
        await SetKeysAsync(profile, KeyA, null, KeyC);
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        ErrorOr<DeviceProfileQueryResponse> loaded = await dispatcher.SendAsync(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(profile)));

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

        ErrorOr<Versioned<ConnectionProfileQueryResponse>> settings =
            await dispatcher.SendVersionedAsync(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(mapped)));
        ErrorOr<Versioned<AddModelDefaultCommandResponse>> added = await dispatcher.SendVersionedAsync(
            new AddModelDefaultCommand(new ConnectionProfileId(mapped), new DeviceModelReference(model)), settings.Value.Version);
        Assert.False(added.IsError, added.IsError ? added.FirstError.Code + ": " + added.FirstError.Description : string.Empty);

        Guid device = await CreateDeviceAsync(dispatcher, model, $"device-{Guid.CreateVersion7()}");

        DeviceProfile profile = await WaitForLiveProfileAsync(device);
        Assert.Equal(mapped, profile.ConnectionProfileId.Value);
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
    public async Task Sync_OpensOneProfilePerDeviceWithout_AndIsIdempotent()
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

        ErrorOr<SyncFromDeviceManagementCommandResponse> first = await dispatcher.SendAsync(new SyncFromDeviceManagementCommand());
        Assert.False(first.IsError, first.IsError ? first.FirstError.Description : string.Empty);
        Assert.True(first.Value.ProfilesOpened >= 1);

        Assert.Equal((1, 1), await CountProfilesAsync(withEvent));
        Assert.Equal((1, 1), await CountProfilesAsync(plain));
        Assert.Equal((0, 0), await CountProfilesAsync(tombstoned));
        Assert.Equal((0, 1), await CountProfilesAsync(retired));
        Assert.Equal(DeviceProfileStatus.Pending, (await LoadByDeviceAsync(plain)).Status);

        ErrorOr<SyncFromDeviceManagementCommandResponse> second = await dispatcher.SendAsync(new SyncFromDeviceManagementCommand());
        Assert.False(second.IsError, second.IsError ? second.FirstError.Description : string.Empty);
        Assert.Equal(0, second.Value.ProfilesOpened);
        Assert.Equal((1, 1), await CountProfilesAsync(plain));
    }

    [Fact]
    public async Task Sync_WhenAProfileIsOpenedMeanwhile_ReturnsARetryableError()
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
            Type inner = services.Last(d => d.ServiceType == typeof(IConnectionProfileRepository)).ImplementationType!;
            services.AddTransient<IConnectionProfileRepository>(provider => new RacingSettingsRepository(
                (IConnectionProfileRepository)ActivatorUtilities.CreateInstance(provider, inner),
                () => OpenProfileAsync(deviceId: racing)));
        }));
        using IServiceScope racingScope = host.Services.CreateScope();
        ISerginDispatcher racingDispatcher = racingScope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        ErrorOr<SyncFromDeviceManagementCommandResponse> raced = await racingDispatcher.SendAsync(new SyncFromDeviceManagementCommand());

        Assert.True(raced.IsError);
        Assert.Equal(ErrorType.Conflict, raced.FirstError.Type);
        Assert.Equal("DeviceProfiles.ChangedMeanwhile", raced.FirstError.Code);
        Assert.Equal((1, 1), await CountProfilesAsync(racing));
        Assert.Equal((0, 0), await CountProfilesAsync(other));

        // Retryable: the next run opens what is still missing.
        ErrorOr<SyncFromDeviceManagementCommandResponse> again = await dispatcher.SendAsync(new SyncFromDeviceManagementCommand());
        Assert.False(again.IsError, again.IsError ? again.FirstError.Description : string.Empty);
        Assert.Equal((1, 1), await CountProfilesAsync(other));
        Assert.Equal((1, 1), await CountProfilesAsync(racing));
    }

    [Fact]
    public async Task Sync_CopiesDevicesAndModels()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await CreateSettingsAsync(dispatcher, isDefault: true);
        (Guid manufacturer, string manufacturerName, Guid model, string modelName) = await CreateNamedModelAsync(dispatcher);
        string deviceText = $"device-{Guid.CreateVersion7()}";
        Guid device = await CreateDeviceAsync(dispatcher, model, deviceText);
        await WaitForLiveProfileAsync(device);

        // The consumers wrote the copy; take it away, as for rows that predate the events.
        await ExecuteAsync(
            """
            DELETE FROM cn.device WHERE device_id = @device;
            DELETE FROM cn.device_model WHERE device_model_id = @model;
            DELETE FROM cn.manufacturer WHERE manufacturer_id = @manufacturer;
            """,
            ("device", device),
            ("model", model),
            ("manufacturer", manufacturer));

        ErrorOr<SyncFromDeviceManagementCommandResponse> synced = await dispatcher.SendAsync(new SyncFromDeviceManagementCommand());

        Assert.False(synced.IsError, synced.IsError ? synced.FirstError.Description : string.Empty);
        Assert.True(synced.Value.DevicesCopied >= 1);
        Assert.True(synced.Value.ModelsCopied >= 1);
        var copy = new DeviceManagementCopyTests(factory);
        Assert.Equal(deviceText, (await copy.ReadDeviceAsync(device))?.DeviceIdText);
        Assert.Equal(modelName, (await copy.ReadModelAsync(model))?.Name);
        Assert.Equal(manufacturerName, (await copy.ReadManufacturerAsync(manufacturer))?.Name);
    }

    [Fact]
    public async Task Sync_NeverOverwritesARowNewerThanTheSync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await CreateSettingsAsync(dispatcher, isDefault: true);
        Guid model = await CreateModelAsync(dispatcher);
        Guid device = await CreateDeviceAsync(dispatcher, model, $"device-{Guid.CreateVersion7()}");
        await WaitForLiveProfileAsync(device);
        var copy = new DeviceManagementCopyTests(factory);
        await copy.DeliverAsync("dm.device.updated.v1", new DeviceUpdatedIntegrationEvent(
            Guid.CreateVersion7(), DateTime.UtcNow.AddHours(1), device, "from-the-future", model));

        ErrorOr<SyncFromDeviceManagementCommandResponse> synced = await dispatcher.SendAsync(new SyncFromDeviceManagementCommand());

        Assert.False(synced.IsError, synced.IsError ? synced.FirstError.Description : string.Empty);
        Assert.Equal("from-the-future", (await copy.ReadDeviceAsync(device))?.DeviceIdText);
    }

    [Fact]
    public async Task Sync_LeavesCopiesItDidNotListAlone()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await CreateSettingsAsync(dispatcher, isDefault: true);
        var copy = new DeviceManagementCopyTests(factory);
        var unseenDevice = Guid.CreateVersion7();
        var unseenModel = Guid.CreateVersion7();
        DateTime at = DateTime.UtcNow.AddMinutes(-5);
        await copy.DeliverAsync("dm.device.created.v1", new DeviceCreatedIntegrationEvent(
            Guid.CreateVersion7(), at, unseenDevice, "unseen-device", unseenModel));
        await copy.DeliverAsync("dm.device-model.added.v1", new DeviceModelAddedIntegrationEvent(
            Guid.CreateVersion7(), at, unseenModel, Guid.CreateVersion7(), "unseen-model", "unseen-maker"));

        ErrorOr<SyncFromDeviceManagementCommandResponse> synced = await dispatcher.SendAsync(new SyncFromDeviceManagementCommand());

        Assert.False(synced.IsError, synced.IsError ? synced.FirstError.Description : string.Empty);
        Assert.Equal("unseen-device", (await copy.ReadDeviceAsync(unseenDevice))?.DeviceIdText);
        CnDeviceModel? model = await copy.ReadModelAsync(unseenModel);
        Assert.NotNull(model);
        Assert.Equal("unseen-model", model.Name);
        Assert.Null(model.RemovedAtUtc);
    }

    [Fact]
    public async Task Sync_WhenAnEventUpdatesACopiedRowMeanwhile_ReturnsARetryableError_AndKeepsTheEvent()
    {
        DateTime future = SourceTime.Of(DateTime.UtcNow.AddHours(1));
        (ErrorOr<SyncFromDeviceManagementCommandResponse> raced, Guid device) = await SyncRacingACopiedDeviceAsync(
            (copy, id, model) => copy.DeliverAsync("dm.device.updated.v1", new DeviceUpdatedIntegrationEvent(
                Guid.CreateVersion7(), future, id, "racer", model)));

        Assert.True(raced.IsError);
        Assert.Equal("DeviceProfiles.ChangedMeanwhile", raced.FirstError.Code);
        CnDevice? row = await new DeviceManagementCopyTests(factory).ReadDeviceAsync(device);
        Assert.Equal("racer", row?.DeviceIdText);
        Assert.Equal(future, row?.SourceOccurredAtUtc);
    }

    [Fact]
    public async Task Sync_WhenACopiedRowIsDeletedMeanwhile_ReturnsARetryableError()
    {
        (ErrorOr<SyncFromDeviceManagementCommandResponse> raced, _) = await SyncRacingACopiedDeviceAsync(
            (copy, id, _) => copy.DeliverAsync("dm.device.deleted.v1", new DeviceDeletedIntegrationEvent(
                Guid.CreateVersion7(), DateTime.UtcNow, id)));

        Assert.True(raced.IsError);
        Assert.Equal(ErrorType.Conflict, raced.FirstError.Type);
        Assert.Equal("DeviceProfiles.ChangedMeanwhile", raced.FirstError.Code);
    }

    /// <summary>
    /// A sync that has loaded a device's copied row, and then, while it resolves settings for a device without a profile
    /// (after the load, before the save), <paramref name="race"/> writes that row through a consumer.
    /// </summary>
    private async Task<(ErrorOr<SyncFromDeviceManagementCommandResponse> Result, Guid Device)> SyncRacingACopiedDeviceAsync(
        Func<DeviceManagementCopyTests, Guid, Guid, Task> race)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await CreateSettingsAsync(dispatcher, isDefault: true);
        Guid model = await CreateModelAsync(dispatcher);
        Guid copied = await CreateDeviceAsync(dispatcher, model, $"device-{Guid.CreateVersion7()}");
        await WaitForLiveProfileAsync(copied);
        await InsertLegacyDeviceAsync(copied);
        var copy = new DeviceManagementCopyTests(factory);

        using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            Type inner = services.Last(d => d.ServiceType == typeof(IConnectionProfileRepository)).ImplementationType!;
            services.AddTransient<IConnectionProfileRepository>(provider => new RacingSettingsRepository(
                (IConnectionProfileRepository)ActivatorUtilities.CreateInstance(provider, inner),
                () => race(copy, copied, model)));
        }));
        using IServiceScope racingScope = host.Services.CreateScope();

        return (await racingScope.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendAsync(new SyncFromDeviceManagementCommand()), copied);
    }

    internal static string UniqueFid2Name()
        => $"SRG00107{System.Security.Cryptography.RandomNumberGenerator.GetInt32(10_000_000, 100_000_000)}";

    /// <summary>A Pending profile written straight through the repository, on the current default (created if there is none).</summary>
    internal async Task<Guid> OpenProfileAsync(LogicalDeviceName? name = null, Guid? deviceId = null)
    {
        Guid settings = await DefaultSettingsIdAsync();
        using IServiceScope scope = factory.Services.CreateScope();
        var profile = DeviceProfile.Open(new DeviceReference(deviceId ?? Guid.CreateVersion7()), new ConnectionProfileId(settings), name);
        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();

        return profile.Id.Value;
    }

    internal async Task SetKeysAsync(Guid profile, string? encryption, string? authentication, string? master)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        ErrorOr<Versioned<SetDeviceKeysCommandResponse>> sent = await dispatcher.SendVersionedAsync(
            new SetDeviceKeysCommand(new DeviceProfileId(profile), encryption, authentication, master), await VersionOfAsync(dispatcher, profile));

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
    }

    private async Task<Guid> DefaultSettingsIdAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ConnectionProfile? defaults = await scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>().GetDefaultAsync();

        return defaults?.Id.Value ?? await CreateSettingsAsync(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>(), isDefault: true);
    }

    private static async Task<RowVersion> VersionOfAsync(ISerginDispatcher dispatcher, Guid profile)
    {
        ErrorOr<Versioned<DeviceProfileQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(profile)));
        Assert.False(loaded.IsError, loaded.IsError ? loaded.FirstError.Description : string.Empty);

        return loaded.Value.Version;
    }

    internal async Task<DeviceProfile> LoadAsync(Guid profile)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetAsync(new DeviceProfileId(profile))
            ?? throw new InvalidOperationException($"Profile {profile} is not live.");
    }

    private async Task<DeviceProfile> LoadByDeviceAsync(Guid deviceId)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetByDeviceAsync(new DeviceReference(deviceId))
            ?? throw new InvalidOperationException($"Device {deviceId} has no live profile.");
    }

    private async Task RetireProfileAsync(Guid profile)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
        profiles.Remove((await profiles.GetAsync(new DeviceProfileId(profile)))!);
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();
    }

    private async Task TombstoneAsync(Guid deviceId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().MarkRetiredAsync(new DeviceReference(deviceId));
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();
    }

    private static async Task<ErrorOr<Versioned<AddModelDefaultCommandResponse>>> AddModelDefaultAsync(
        ISerginDispatcher dispatcher, Guid settings, DeviceModelReference model)
    {
        ErrorOr<Versioned<ConnectionProfileQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(settings)));

        return await dispatcher.SendVersionedAsync(new AddModelDefaultCommand(new ConnectionProfileId(settings), model), loaded.Value.Version);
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

    internal async Task ExecuteAsync(string sql, params (string Name, Guid Value)[] parameters)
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
            "SELECT count(*) FILTER (WHERE deleted_at_utc IS NULL)::int, count(*)::int FROM cn.device_profile WHERE device_id = @id;";
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = deviceId;
        command.Parameters.Add(parameter);

        await using DbDataReader reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return (reader.GetInt32(0), reader.GetInt32(1));
    }

    internal async Task<DeviceProfile> WaitForLiveProfileAsync(Guid deviceId)
    {
        IOutboxRelaySource dm = factory.Services.GetServices<IOutboxRelaySource>().Single(source => source.Schema == "dm");
        DateTime deadline = DateTime.UtcNow + deliveryTimeout;

        while (true)
        {
            await dm.RelayOnceAsync(CancellationToken.None);

            using (IServiceScope scope = factory.Services.CreateScope())
            {
                if (await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetByDeviceAsync(new DeviceReference(deviceId)) is { } found)
                {
                    return found;
                }
            }

            Assert.True(DateTime.UtcNow < deadline, "The device event did not reach the Connector in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }
    }

    internal static async Task<Guid> CreateSettingsAsync(ISerginDispatcher dispatcher, bool isDefault)
    {
        ErrorOr<CreateConnectionProfileCommandResponse> created = await dispatcher.SendAsync(new CreateConnectionProfileCommand(
            new ConnectionProfileName($"profile-{Guid.CreateVersion7()}"), new ClientSap(1), new ClientSystemTitle("SRG00001"),
            new SecurityPolicy(3), new TimeoutSeconds(30), new MaxPduSize(1024), isDefault));

        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);
        return created.Value.Id;
    }

    internal static async Task<Guid> CreateModelAsync(ISerginDispatcher dispatcher)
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

    internal static async Task<(Guid Manufacturer, string ManufacturerName, Guid Model, string ModelName)> CreateNamedModelAsync(
        ISerginDispatcher dispatcher)
    {
        string manufacturerName = $"manufacturer-{Guid.CreateVersion7()}";
        string modelName = $"model-{Guid.CreateVersion7()}";
        ErrorOr<CreateManufacturerCommandResponse> manufacturer = await dispatcher.SendAsync(
            new CreateManufacturerCommand(new ManufacturerName(manufacturerName), Address: null));
        Assert.False(manufacturer.IsError, manufacturer.IsError ? manufacturer.FirstError.Description : string.Empty);
        var manufacturerId = new ManufacturerId(manufacturer.Value.Id);

        ErrorOr<AddDeviceModelCommandResponse> model = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturerId.Value, new AddDeviceModelCommand(manufacturerId, new DeviceModelName(modelName)));
        Assert.False(model.IsError, model.IsError ? model.FirstError.Description : string.Empty);

        return (manufacturerId.Value, manufacturerName, model.Value.Id, modelName);
    }

    internal static async Task<Guid> CreateDeviceAsync(ISerginDispatcher dispatcher, Guid model, string deviceId)
    {
        ErrorOr<CreateDeviceCommandResponse> created = await dispatcher.SendAsync(
            new CreateDeviceCommand(new DeviceId(deviceId), new DeviceModelInternalId(model)));
        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);

        return created.Value.Id;
    }

    /// <summary>Runs <c>race</c> once, the first time the handler asks for a model's settings, then answers as the real one.</summary>
    private sealed class RacingSettingsRepository(IConnectionProfileRepository inner, Func<Task> race) : IConnectionProfileRepository
    {
        private Func<Task>? pending = race;

        public async Task<ConnectionProfile?> GetForModelAsync(Guid deviceModelId, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref pending, null) is { } run)
            {
                await run();
            }

            return await inner.GetForModelAsync(deviceModelId, cancellationToken);
        }

        public Task<ConnectionProfile?> GetDefaultAsync(CancellationToken cancellationToken = default) => inner.GetDefaultAsync(cancellationToken);

        public Task<bool> IsTakenByOtherAsync(ConnectionProfileName key, ConnectionProfileId exceptId, CancellationToken cancellationToken = default)
            => inner.IsTakenByOtherAsync(key, exceptId, cancellationToken);

        public ValueTask<ConnectionProfile?> GetAsync(ConnectionProfileId id, CancellationToken cancellationToken = default) => inner.GetAsync(id, cancellationToken);

        public Task<bool> ExistsAsync(ConnectionProfileId id, CancellationToken cancellationToken = default) => inner.ExistsAsync(id, cancellationToken);

        public void Insert(ConnectionProfile aggregate) => inner.Insert(aggregate);

        public void Remove(ConnectionProfile aggregate) => inner.Remove(aggregate);

        public Task<bool> IsTakenAsync(ConnectionProfileName key, CancellationToken cancellationToken = default) => inner.IsTakenAsync(key, cancellationToken);
    }
}
