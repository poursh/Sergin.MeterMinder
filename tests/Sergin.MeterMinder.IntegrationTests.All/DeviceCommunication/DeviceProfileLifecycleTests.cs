using System.Data.Common;
using System.Security.Cryptography;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Delete;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Update;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.DeviceManagement.Infrastructure.Data;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Events.Integration;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.Infrastructure.Events.Integration;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// A device profile follows its device: DeviceManagement's <c>dm.device.created.v1</c> opens a Pending profile on the
/// default connection profile (with the name pre-filled from an FID2 device id), a redelivery opens no second one,
/// <c>dm.device.deleted.v1</c> retires it, and a settings record a live profile uses cannot be deleted. The events are
/// delivered by manual passes of the <c>dm</c> relay source; the host's background relay may deliver a row first, which
/// changes nothing here, since every pass claims with <c>FOR UPDATE SKIP LOCKED</c> and the test waits for the outcome.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceProfileLifecycleTests(SerginWebApiFactory<Program> factory)
{
    private static readonly TimeSpan deliveryTimeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task DeviceCreated_OpensAPendingProfile_InheritingItsConnectionProfile()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await CreateDefaultSettingsAsync(dispatcher);

        Guid deviceId = await CreateDeviceAsync(dispatcher, $"device-{Guid.CreateVersion7()}");

        DeviceProfile profile = await WaitForLiveProfileAsync(deviceId);
        Assert.Null(profile.ConnectionProfileId);
        Assert.Equal(DeviceProfileStatus.Pending, profile.Status);
        Assert.Null(profile.LogicalDeviceName);
        Assert.Null(profile.SystemTitle);
        Assert.Null(profile.HighestPushCounter);
        Assert.Null(profile.LastReadAtUtc);
    }

    [Fact]
    public async Task DeviceCreated_OnAnFid2Model_WithAnFid2DeviceId_PrefillsTheName()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await CreateDefaultSettingsAsync(dispatcher);
        string name = UniqueFid2Name();

        Guid deviceId = await CreateDeviceAsync(dispatcher, name, fid2: true);

        DeviceProfile profile = await WaitForLiveProfileAsync(deviceId);
        Assert.Equal(new LogicalDeviceName(name), profile.LogicalDeviceName);
        Assert.Equal(Fid2Standard.Derive(new LogicalDeviceName(name)), profile.SystemTitle);
        Assert.Equal(DeviceProfileStatus.Pending, profile.Status);
        Assert.Equal(DeviceProfilePendingReason.KeyMissing, profile.PendingReason);
    }

    [Fact]
    public async Task DeviceCreated_DeliveredTwice_OpensOneProfile()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await CreateDefaultSettingsAsync(dispatcher);
        Guid deviceId = await CreateDeviceAsync(dispatcher, $"device-{Guid.CreateVersion7()}");
        await WaitForLiveProfileAsync(deviceId);

        // The row is processed by now, so no relay pass races these two deliveries of the same message.
        IntegrationEventEnvelope envelope = await ReadEnvelopeAsync("dm.device.created.v1", deviceId);
        InProcessIntegrationEventDispatcher transport = factory.Services.GetRequiredService<InProcessIntegrationEventDispatcher>();
        await transport.DispatchAsync(envelope, CancellationToken.None);
        await transport.DispatchAsync(envelope, CancellationToken.None);

        (int live, int all) = await CountProfilesAsync(deviceId);
        Assert.Equal(1, live);
        Assert.Equal(1, all);
    }

    [Fact]
    public async Task DeviceDeleted_RetiresTheProfile()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await CreateDefaultSettingsAsync(dispatcher);
        Guid deviceId = await CreateDeviceAsync(dispatcher, $"device-{Guid.CreateVersion7()}");
        await WaitForLiveProfileAsync(deviceId);

        await DeleteDeviceAsync(dispatcher, deviceId);

        await WaitUntilAsync(async () => await CountProfilesAsync(deviceId) == (0, 1));
    }

    [Fact]
    public async Task ADeviceRecreatedWithTheSameDeviceId_OpensANewProfile()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await CreateDefaultSettingsAsync(dispatcher);
        string name = UniqueFid2Name();
        Guid first = await CreateDeviceAsync(dispatcher, name, fid2: true);
        DeviceProfile firstProfile = await WaitForLiveProfileAsync(first);
        await DeleteDeviceAsync(dispatcher, first);
        await WaitUntilAsync(async () => await CountProfilesAsync(first) == (0, 1));

        Guid second = await CreateDeviceAsync(dispatcher, name, fid2: true);

        DeviceProfile secondProfile = await WaitForLiveProfileAsync(second);
        Assert.NotEqual(firstProfile.Id, secondProfile.Id);
        Assert.Equal(new LogicalDeviceName(name), secondProfile.LogicalDeviceName);
        Assert.Equal((0, 1), await CountProfilesAsync(first));
    }

    [Fact]
    public async Task DeleteConnectionProfile_InUse_IsAValidationError()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Guid settingsId = await CreateDefaultSettingsAsync(dispatcher);
        Guid deviceId = await CreateDeviceAsync(dispatcher, $"device-{Guid.CreateVersion7()}");
        DeviceProfile profile = await WaitForLiveProfileAsync(deviceId);

        // A new profile inherits; this one names the record itself.
        ErrorOr<Versioned<DeviceProfileQueryResponse>> current = await dispatcher.SendVersionedAsync(new GetDeviceProfileByIdQueryCommand(profile.Id));
        ErrorOr<Versioned<UpdateDeviceProfileCommandResponse>> named = await dispatcher.SendVersionedAsync(
            new UpdateDeviceProfileCommand(profile.Id, null, null, new ConnectionProfileId(settingsId)), current.Value.Version);
        Assert.False(named.IsError, named.IsError ? named.FirstError.Description : string.Empty);

        ErrorOr<Versioned<ConnectionProfileQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(settingsId)));
        ErrorOr<Versioned<DeleteConnectionProfileCommandResponse>> deleted = await dispatcher.SendVersionedAsync(
            new DeleteConnectionProfileCommand(new ConnectionProfileId(settingsId)), loaded.Value.Version);

        Assert.True(deleted.IsError);
        Error error = Assert.Single(deleted.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(DeleteConnectionProfileCommand.Id), error.Code);
    }

    // Delivery is unordered: a delete that overtakes its create (the create retried for lack of a default, say) leaves a
    // tombstone, and the create that follows opens nothing. Envelopes by hand, for a device dm never saw, so no relay pass
    // delivers either message in the other order.
    [Fact]
    public async Task DeviceDeleted_BeforeCreated_OpensNoProfile()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await CreateDefaultSettingsAsync(dispatcher);
        var deviceId = Guid.CreateVersion7();
        IIntegrationEventSerializer serializer = factory.Services.GetRequiredService<IIntegrationEventSerializer>();
        InProcessIntegrationEventDispatcher transport = factory.Services.GetRequiredService<InProcessIntegrationEventDispatcher>();

        await transport.DispatchAsync(
            Envelope(serializer, "dm.device.deleted.v1", new DeviceDeletedIntegrationEvent(Guid.CreateVersion7(), DateTime.UtcNow, deviceId)),
            CancellationToken.None);
        await transport.DispatchAsync(
            Envelope(serializer, "dm.device.created.v1", new DeviceCreatedIntegrationEvent(
                Guid.CreateVersion7(), DateTime.UtcNow, deviceId, UniqueFid2Name(), Guid.CreateVersion7())),
            CancellationToken.None);

        Assert.Equal((0, 0), await CountProfilesAsync(deviceId));
    }

    private static IntegrationEventEnvelope Envelope(IIntegrationEventSerializer serializer, string type, IIntegrationEvent integrationEvent)
        => new(Guid.CreateVersion7(), type, serializer.Serialize(integrationEvent), integrationEvent.OccurredOnUtc, $"test-{Guid.CreateVersion7()}", null);

    private static string UniqueFid2Name()
        => $"SRG00107{RandomNumberGenerator.GetInt32(10_000_000, 100_000_000)}";

    private async Task<DeviceProfile> WaitForLiveProfileAsync(Guid deviceId)
    {
        DeviceProfile? found = null;
        await WaitUntilAsync(async () =>
        {
            using IServiceScope scope = factory.Services.CreateScope();
            found = await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>()
                .GetByDeviceAsync(new DeviceReference(deviceId));
            return found is not null;
        });

        return found!;
    }

    // One manual pass of the dm relay per round, then the check; the background relay may have delivered first.
    private async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        IOutboxRelaySource dm = factory.Services.GetServices<IOutboxRelaySource>().Single(source => source.Schema == "dm");
        DateTime deadline = DateTime.UtcNow + deliveryTimeout;

        while (true)
        {
            await dm.RelayOnceAsync(CancellationToken.None);

            if (await condition())
            {
                return;
            }

            Assert.True(DateTime.UtcNow < deadline, "The device event did not reach the Connector in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }
    }

    private async Task<(int Live, int All)> CountProfilesAsync(Guid deviceId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT count(*) FILTER (WHERE deleted_at_utc IS NULL)::int, count(*)::int FROM dc.device_profile WHERE device_id = @id;";
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = deviceId;
        command.Parameters.Add(parameter);

        await using DbDataReader reader = await command.ExecuteReaderAsync();
        await reader.ReadAsync();
        return (reader.GetInt32(0), reader.GetInt32(1));
    }

    private async Task<IntegrationEventEnvelope> ReadEnvelopeAsync(string type, Guid deviceId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceManagementDbContext context = scope.ServiceProvider.GetRequiredService<IDeviceManagementDbContext>();

        List<OutboxMessage> rows = await context.Set<OutboxMessage>().AsNoTracking()
            .Where(message => message.Type == type)
            .ToListAsync();
        OutboxMessage row = Assert.Single(rows, row => row.Content.Contains(deviceId.ToString(), StringComparison.OrdinalIgnoreCase));

        return new IntegrationEventEnvelope(row.Id, row.Type, row.Content, row.OccurredOnUtc, row.CorrelationId, row.CausationId);
    }

    private static async Task<Guid> CreateDefaultSettingsAsync(ISerginDispatcher dispatcher)
    {
        ErrorOr<CreateConnectionProfileCommandResponse> created = await dispatcher.SendAsync(new CreateConnectionProfileCommand(
            new ConnectionProfileName($"profile-{Guid.CreateVersion7()}"), new ClientSap(1), new ClientSystemTitle("SRG00001"),
            new SecurityPolicy(3), new TimeoutSeconds(30), new MaxPduSize(1024), IsDefault: true));

        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);
        return created.Value.Id;
    }

    /// <summary>A device on a new model; with <paramref name="fid2"/>, the model's profile is set to FID2 before the device is created.</summary>
    private async Task<Guid> CreateDeviceAsync(ISerginDispatcher dispatcher, string deviceId, bool fid2 = false)
    {
        ErrorOr<CreateManufacturerCommandResponse> manufacturer = await dispatcher.SendAsync(
            new CreateManufacturerCommand(new ManufacturerName($"manufacturer-{Guid.CreateVersion7()}"), Address: null));
        Assert.False(manufacturer.IsError, manufacturer.IsError ? manufacturer.FirstError.Description : string.Empty);
        var manufacturerId = new ManufacturerId(manufacturer.Value.Id);

        ErrorOr<AddDeviceModelCommandResponse> model = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturerId.Value, new AddDeviceModelCommand(manufacturerId, new DeviceModelName($"model-{Guid.CreateVersion7()}")));
        Assert.False(model.IsError, model.IsError ? model.FirstError.Description : string.Empty);

        if (fid2)
        {
            await MakeFid2Async(model.Value.Id);
        }

        ErrorOr<CreateDeviceCommandResponse> created = await dispatcher.SendAsync(
            new CreateDeviceCommand(new DeviceId(deviceId), new DeviceModelInternalId(model.Value.Id)));
        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);

        return created.Value.Id;
    }

    private async Task MakeFid2Async(Guid model)
    {
        await WaitUntilAsync(async () =>
        {
            using IServiceScope scope = factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().GetByModelAsync(new DeviceModelReference(model)) is not null;
        });

        using IServiceScope unit = factory.Services.CreateScope();
        DeviceModelProfile loaded = (await unit.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>()
            .GetByModelAsync(new DeviceModelReference(model)))!;
        loaded.Update(Fid2Standard.StandardCode, null);
        await unit.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private static async Task DeleteDeviceAsync(ISerginDispatcher dispatcher, Guid deviceId)
    {
        ErrorOr<DeleteDeviceCommandResponse> deleted =
            await dispatcher.SendAtDeviceVersionAsync(deviceId, new DeleteDeviceCommand(new DeviceIntenralId(deviceId)));

        Assert.False(deleted.IsError, deleted.IsError ? deleted.FirstError.Description : string.Empty);
    }
}
