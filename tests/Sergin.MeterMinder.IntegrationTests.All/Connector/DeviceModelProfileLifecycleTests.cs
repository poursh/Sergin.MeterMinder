using System.Data.Common;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Application;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Sync;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;
using Sergin.SharedKernel.Application.Events.Integration;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.Infrastructure.Events.Integration;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// A device model profile is opened (Generic, nothing else) when DeviceManagement adds a model and retired when it removes
/// it, and Sync opens the missing ones and fills the model of the device profiles that have none. Envelopes by hand, for
/// ids dm never saw, so the order is the test's.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceModelProfileLifecycleTests(SerginWebApiFactory<Program> factory)
{
    private static readonly DateTime t0 = new(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc);

    private readonly DeviceManagementCopyTests copy = new(factory);
    private readonly DeviceProfileCommandTests commands = new(factory);

    [Fact]
    public async Task ModelAdded_OpensGenericModelProfile()
    {
        var modelId = Guid.CreateVersion7();
        var added = new DeviceModelAddedIntegrationEvent(Guid.CreateVersion7(), t0, modelId, Guid.CreateVersion7(), "model", "maker");

        IntegrationEventEnvelope envelope = Envelope("dm.device-model.added.v1", added);
        InProcessIntegrationEventDispatcher transport = factory.Services.GetRequiredService<InProcessIntegrationEventDispatcher>();
        await transport.DispatchAsync(envelope, CancellationToken.None);
        await transport.DispatchAsync(envelope, CancellationToken.None);

        DeviceModelProfile? profile = await LiveAsync(modelId);
        Assert.NotNull(profile);
        Assert.Equal(DeviceStandardCode.Generic, profile.Standard);
        Assert.Null(profile.ConnectionProfileId);
        Assert.Null(profile.EncryptionKey);
        Assert.Null(profile.AuthenticationKey);
        Assert.Null(profile.MasterKey);

        await copy.DeliverAsync("dm.device-model.added.v1", added with { Id = Guid.CreateVersion7(), OccurredOnUtc = t0.AddSeconds(1) });
        Assert.Equal(1, await CountAsync(modelId));
    }

    [Fact]
    public async Task ModelAdded_AfterRemoval_OpensNone()
    {
        var modelId = Guid.CreateVersion7();
        var manufacturerId = Guid.CreateVersion7();
        await copy.DeliverAsync("dm.device-model.removed.v1", new DeviceModelRemovedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(1), modelId, manufacturerId, "gone"));

        await copy.DeliverAsync("dm.device-model.added.v1", new DeviceModelAddedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(2), modelId, manufacturerId, "late", "maker"));

        Assert.Equal(0, await CountAsync(modelId));
        Assert.Null(await LiveAsync(modelId));
    }

    [Fact]
    public async Task ModelRemoved_RetiresModelProfile()
    {
        var modelId = Guid.CreateVersion7();
        var manufacturerId = Guid.CreateVersion7();
        await copy.DeliverAsync("dm.device-model.added.v1", new DeviceModelAddedIntegrationEvent(
            Guid.CreateVersion7(), t0, modelId, manufacturerId, "model", "maker"));
        Assert.NotNull(await LiveAsync(modelId));

        await copy.DeliverAsync("dm.device-model.removed.v1", new DeviceModelRemovedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(1), modelId, manufacturerId, "model"));

        Assert.Null(await LiveAsync(modelId));
        Assert.Equal(1, await CountAsync(modelId));
        Assert.Equal(0, await CountAsync(modelId, liveOnly: true));
    }

    [Fact]
    public async Task ModelProfile_RemovedAndSaved_IsNotFoundInTheSameScope()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceModelProfileRepository repository = scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>();
        IConnectorUnitOfWork unitOfWork = scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>();
        var modelId = new DeviceModelReference(Guid.CreateVersion7());
        var profile = DeviceModelProfile.Open(modelId);
        repository.Insert(profile);
        await unitOfWork.SaveChangesAsync();
        Assert.Same(profile, await repository.GetByModelAsync(modelId));

        repository.Remove(profile);
        Assert.Null(await repository.GetByModelAsync(modelId));
        await unitOfWork.SaveChangesAsync();

        Assert.Null(await repository.GetByModelAsync(modelId));
        Assert.Empty(await repository.GetByModelsAsync([modelId]));
    }

    [Fact]
    public async Task DeviceProfiles_ByModel_AreLiveOnly_AndSeeThePendingOnes()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceProfileRepository repository = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
        IConnectorUnitOfWork unitOfWork = scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>();
        var modelId = new DeviceModelReference(Guid.CreateVersion7());
        Guid settings = await DeviceProfileCommandTests.CreateSettingsAsync(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>(), isDefault: false);
        var profile = DeviceProfile.Open(new DeviceReference(Guid.CreateVersion7()), new ConnectionProfileId(settings), null);
        profile.AttachToModel(modelId);
        repository.Insert(profile);

        Assert.Same(profile, Assert.Single(await repository.GetByModelAsync(modelId)));

        await unitOfWork.SaveChangesAsync();
        Assert.Same(profile, Assert.Single(await repository.GetByModelAsync(modelId)));

        repository.Remove(profile);
        Assert.Empty(await repository.GetByModelAsync(modelId));
        await unitOfWork.SaveChangesAsync();
        Assert.Empty(await repository.GetByModelAsync(modelId));
    }

    [Fact]
    public async Task Sync_OpensMissingModelProfiles()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await DeviceProfileCommandTests.CreateSettingsAsync(dispatcher, isDefault: true);
        Guid model = await DeviceProfileCommandTests.CreateModelAsync(dispatcher);
        await WaitForModelProfileAsync(model);

        // As a model from before the events: DM's model with no Connector profile.
        await commands.ExecuteAsync("DELETE FROM cn.device_model_profile WHERE device_model_id = @id;", ("id", model));
        Assert.Null(await LiveAsync(model));

        ErrorOr<SyncFromDeviceManagementCommandResponse> first = await dispatcher.SendAsync(new SyncFromDeviceManagementCommand());
        Assert.False(first.IsError, first.IsError ? first.FirstError.Description : string.Empty);
        Assert.True(first.Value.ModelProfilesOpened >= 1);
        DeviceModelProfile? opened = await LiveAsync(model);
        Assert.NotNull(opened);
        Assert.Equal(DeviceStandardCode.Generic, opened.Standard);

        ErrorOr<SyncFromDeviceManagementCommandResponse> second = await dispatcher.SendAsync(new SyncFromDeviceManagementCommand());
        Assert.False(second.IsError, second.IsError ? second.FirstError.Description : string.Empty);
        Assert.Equal(0, second.Value.ModelProfilesOpened);
        Assert.Equal(1, await CountAsync(model));
    }

    [Fact]
    public async Task Sync_FillsMissingModelId_OfLiveDeviceProfiles()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await DeviceProfileCommandTests.CreateSettingsAsync(dispatcher, isDefault: true);
        Guid model = await DeviceProfileCommandTests.CreateModelAsync(dispatcher);
        Guid device = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, $"device-{Guid.CreateVersion7()}");
        DeviceProfile profile = await commands.WaitForLiveProfileAsync(device);
        await commands.ExecuteAsync("UPDATE cn.device_profile SET device_model_id = NULL WHERE id = @id;", ("id", profile.Id.Value));

        ErrorOr<SyncFromDeviceManagementCommandResponse> synced = await dispatcher.SendAsync(new SyncFromDeviceManagementCommand());

        Assert.False(synced.IsError, synced.IsError ? synced.FirstError.Description : string.Empty);
        Assert.Equal(model, (await commands.LoadAsync(profile.Id.Value)).DeviceModelId?.Value);
    }

    [Fact]
    public async Task Sync_SkipsAProfileWhoseKeysCannotBeRead_AndStillFillsTheOthers()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await DeviceProfileCommandTests.CreateSettingsAsync(dispatcher, isDefault: true);
        Guid model = await DeviceProfileCommandTests.CreateModelAsync(dispatcher);
        Guid goodDevice = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, $"device-{Guid.CreateVersion7()}");
        Guid badDevice = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, $"device-{Guid.CreateVersion7()}");
        Guid good = (await commands.WaitForLiveProfileAsync(goodDevice)).Id.Value;
        Guid bad = (await commands.WaitForLiveProfileAsync(badDevice)).Id.Value;
        await commands.ExecuteAsync("UPDATE cn.device_profile SET device_model_id = NULL WHERE id = @id;", ("id", good));

        // Keys no key ring protected: loading this profile fails, which must not fail the run.
        await commands.ExecuteAsync(
            "UPDATE cn.device_profile SET device_model_id = NULL, encryption_key = decode(repeat('ab', 64), 'hex') WHERE id = @id;", ("id", bad));

        try
        {
            ErrorOr<SyncFromDeviceManagementCommandResponse> synced = await dispatcher.SendAsync(new SyncFromDeviceManagementCommand());

            Assert.False(synced.IsError, synced.IsError ? synced.FirstError.Description : string.Empty);
            Assert.Equal(model, await ScalarAsync<Guid?>("SELECT device_model_id FROM cn.device_profile WHERE id = @id;", good));
            Assert.Null(await ScalarAsync<Guid?>("SELECT device_model_id FROM cn.device_profile WHERE id = @id;", bad));
        }
        finally
        {
            // The row would fail every other test that loads the profiles.
            await commands.ExecuteAsync("DELETE FROM cn.device_profile WHERE id = @id;", ("id", bad));
        }
    }

    // Task 4 removes the skip. The status the readiness rule gives is the only part the old rule cannot answer.
    [Fact(Skip = "Task 4")]
    public async Task Sync_FillsModelIdAndReassessesExistingProfiles()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await DeviceProfileCommandTests.CreateSettingsAsync(dispatcher, isDefault: true);
        Guid model = await DeviceProfileCommandTests.CreateModelAsync(dispatcher);
        Guid device = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, $"device-{Guid.CreateVersion7()}");
        Guid profile = (await commands.WaitForLiveProfileAsync(device)).Id.Value;

        // Ready with no keys at all, and no model: a row as an older build left it.
        await commands.ExecuteAsync(
            "UPDATE cn.device_profile SET device_model_id = NULL, status = 'Ready', pending_reason = NULL WHERE id = @id;", ("id", profile));

        ErrorOr<SyncFromDeviceManagementCommandResponse> synced = await dispatcher.SendAsync(new SyncFromDeviceManagementCommand());

        Assert.False(synced.IsError, synced.IsError ? synced.FirstError.Description : string.Empty);
        Assert.Equal(model, await ScalarAsync<Guid?>("SELECT device_model_id FROM cn.device_profile WHERE id = @id;", profile));
        Assert.Equal("Pending", await ScalarAsync<string?>("SELECT status FROM cn.device_profile WHERE id = @id;", profile));
    }

    // Task 4 removes the skip. Lines marked "Task 4" may need adjusting to its API: AttachToModel then raises
    // DeviceProfileChanged, and the profiles' readiness follows the model profile's standard and keys.
    [Fact(Skip = "Task 4")]
    public async Task ModelRemoved_ReassessesItsDeviceProfiles()
    {
        const string keyA = "000102030405060708090A0B0C0D0E0F";
        const string keyB = "101112131415161718191A1B1C1D1E1F";
        const string keyC = "202122232425262728292A2B2C2D2E2F";

        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await DeviceProfileCommandTests.CreateSettingsAsync(dispatcher, isDefault: true);
        (Guid manufacturer, _, Guid model, string modelName) = await DeviceProfileCommandTests.CreateNamedModelAsync(dispatcher);
        await WaitForModelProfileAsync(model);

        // The model follows FID2 and holds all three default keys.
        using (IServiceScope unit = factory.Services.CreateScope())
        {
            DeviceModelProfile modelProfile = (await unit.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>()
                .GetByModelAsync(new DeviceModelReference(model)))!;
            modelProfile.Update(DeviceStandardCode.Fid2, null);
            modelProfile.SetDefaultKeys(KeyOf(1), KeyOf(2), KeyOf(3));
            await unit.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();
        }

        // One device inherits every key; the other holds three of its own. Both are FID2 names.
        Guid inheriting = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, DeviceProfileCommandTests.UniqueFid2Name());
        Guid own = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, DeviceProfileCommandTests.UniqueFid2Name());
        DeviceProfile inheritingProfile = await commands.WaitForLiveProfileAsync(inheriting);
        DeviceProfile ownProfile = await commands.WaitForLiveProfileAsync(own);
        await commands.SetKeysAsync(ownProfile.Id.Value, keyA, keyB, keyC);
        await AttachAsync(inheritingProfile.Id.Value, model); // Task 4: Open may already record the model.
        await AttachAsync(ownProfile.Id.Value, model);
        Assert.Equal("Ready", await ScalarAsync<string?>("SELECT status FROM cn.device_profile WHERE id = @id;", inheritingProfile.Id.Value)); // Task 4
        Assert.Equal("Ready", await ScalarAsync<string?>("SELECT status FROM cn.device_profile WHERE id = @id;", ownProfile.Id.Value));

        await copy.DeliverAsync("dm.device-model.removed.v1", new DeviceModelRemovedIntegrationEvent(
            Guid.CreateVersion7(), DateTime.UtcNow, model, manufacturer, modelName));

        Assert.Equal("Pending", await ScalarAsync<string?>("SELECT status FROM cn.device_profile WHERE id = @id;", inheritingProfile.Id.Value));
        Assert.Equal("KeyMissing", await ScalarAsync<string?>("SELECT pending_reason FROM cn.device_profile WHERE id = @id;", inheritingProfile.Id.Value));
        Assert.Equal("Ready", await ScalarAsync<string?>("SELECT status FROM cn.device_profile WHERE id = @id;", ownProfile.Id.Value));
    }

    private static DeviceKey KeyOf(byte seed) => new([.. Enumerable.Range(0, DeviceKey.Length).Select(i => (byte)(seed * 16 + i))]);

    private async Task AttachAsync(Guid profile, Guid model)
    {
        using IServiceScope unit = factory.Services.CreateScope();
        DeviceProfile loaded = (await unit.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetAsync(new DeviceProfileId(profile)))!;
        loaded.AttachToModel(new DeviceModelReference(model));
        await unit.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();
    }

    private async Task<T?> ScalarAsync<T>(string sql, Guid id)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();

        // Every statement is a literal in this class; the id goes in as a parameter.
#pragma warning disable CA2100
        command.CommandText = sql;
#pragma warning restore CA2100
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = id;
        command.Parameters.Add(parameter);

        object? value = await command.ExecuteScalarAsync();

        return value is null or DBNull ? default : (T)value;
    }

    private IntegrationEventEnvelope Envelope(string type, DeviceModelAddedIntegrationEvent integrationEvent)
    {
        IIntegrationEventSerializer serializer = factory.Services.GetRequiredService<IIntegrationEventSerializer>();
        return new(Guid.CreateVersion7(), type, serializer.Serialize(integrationEvent), integrationEvent.OccurredOnUtc, $"test-{Guid.CreateVersion7()}", null);
    }

    private async Task<DeviceModelProfile?> LiveAsync(Guid modelId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().GetByModelAsync(new DeviceModelReference(modelId));
    }

    private async Task WaitForModelProfileAsync(Guid modelId)
    {
        IOutboxRelaySource dm = factory.Services.GetServices<IOutboxRelaySource>().Single(source => source.Schema == "dm");
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);

        while (await LiveAsync(modelId) is null)
        {
            await dm.RelayOnceAsync(CancellationToken.None);
            Assert.True(DateTime.UtcNow < deadline, "The model event did not reach the Connector in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }
    }

    private async Task<int> CountAsync(Guid modelId, bool liveOnly = false)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT count(*)::int FROM cn.device_model_profile WHERE device_model_id = @id AND (NOT @liveOnly OR deleted_at_utc IS NULL);";
        DbParameter flag = command.CreateParameter();
        flag.ParameterName = "liveOnly";
        flag.Value = liveOnly;
        command.Parameters.Add(flag);
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = modelId;
        command.Parameters.Add(parameter);

        return (int)(await command.ExecuteScalarAsync())!;
    }
}
