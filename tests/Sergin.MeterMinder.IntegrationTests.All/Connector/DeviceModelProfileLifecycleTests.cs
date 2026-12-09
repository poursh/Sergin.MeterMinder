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

    [Fact(Skip = "Task 4")]
    public async Task Sync_FillsModelIdAndReassessesExistingProfiles()
    {
        // A live profile whose model id is NULL and whose status says Ready though it has no keys: after Sync its
        // device_model_id is the copy's model and its status is Pending. Needs the readiness rule (Task 4).
        await Task.CompletedTask;
    }

    [Fact(Skip = "Task 4")]
    public async Task ModelRemoved_ReassessesItsDeviceProfiles()
    {
        // A device inheriting all keys from a FID2 model profile is Ready; after removed.v1 it is Pending KeyMissing; a
        // second device with three own keys on the same model stays Ready. Needs the readiness rule (Task 4).
        await Task.CompletedTask;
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
