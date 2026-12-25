using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.Connector;
using Sergin.MeterMinder.Connector.Application;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.Connector.Infrastructure.Data;
using Sergin.MeterMinder.Connector.Infrastructure.Dlms;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// The listener's view of the device profiles in <c>cn</c>: a Ready profile by its system title with its keys in clear and its
/// settings; nothing for a Pending or retired profile or one whose keys cannot be unprotected; a push counter accepted only
/// above the highest one, by one atomic update; and a read recorded as a <c>cn.device.read.v1</c> outbox row.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class EfDeviceDirectoryTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task FindReady_ReturnsTheEndpointWithUnprotectedKeys()
    {
        DeviceKey encryption = NewKey();
        DeviceKey authentication = NewKey();
        (DeviceProfile profile, Guid settingsId) = await SaveProfileAsync(UniqueName(), encryption, authentication, NewKey());

        DeviceEndpoint? endpoint = await Directory().FindReadyAsync(profile.SystemTitle!.Value, CancellationToken.None);

        Assert.NotNull(endpoint);
        Assert.Equal(profile.Id.Value, endpoint.ProfileId);
        Assert.Equal(profile.LogicalDeviceName!.Value, endpoint.LogicalDeviceName);
        Assert.Equal(encryption.Value, endpoint.EncryptionKey);
        Assert.Equal(authentication.Value, endpoint.AuthenticationKey);
        Assert.Equal(7, endpoint.ClientSap);
        Assert.Equal("SRGHES01", endpoint.ClientSystemTitle);
        Assert.Equal(3, endpoint.SecurityPolicy);
        Assert.Equal(TimeSpan.FromSeconds(45), endpoint.ResponseTimeout);
        Assert.Equal(1024, endpoint.MaxPduSize);
        Assert.Equal(TimeSpan.FromSeconds(10), endpoint.IdentificationTimeout);
        Assert.NotEqual(Guid.Empty, settingsId);
    }

    [Fact]
    public async Task FindReady_PendingOrRetired_ReturnsNull()
    {
        (DeviceProfile pending, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), master: null);
        (DeviceProfile retired, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());
        await RetireAsync(retired.Id);

        Assert.Null(await Directory().FindReadyAsync(pending.SystemTitle!.Value, CancellationToken.None));
        Assert.Null(await Directory().FindReadyAsync(retired.SystemTitle!.Value, CancellationToken.None));
    }

    [Fact]
    public async Task FindReady_UnknownTitle_ReturnsNull()
        => Assert.Null(await Directory().FindReadyAsync(Fid2Standard.Derive(new LogicalDeviceName(UniqueName())).Value, CancellationToken.None));

    // An unreadable key refuses that meter alone: the lookup answers null rather than throwing into the listener.
    [Fact]
    public async Task FindReady_KeysThatCannotBeUnprotected_ReturnsNull()
    {
        (DeviceProfile profile, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());
        await OverwriteEncryptionKeyAsync(profile.Id.Value, RandomNumberGenerator.GetBytes(64));

        Assert.Null(await Directory().FindReadyAsync(profile.SystemTitle!.Value, CancellationToken.None));
    }

    [Fact]
    public async Task TryAcceptPushCounter_TwoConcurrentCallsWithOneCounter_AcceptExactlyOne()
    {
        (DeviceProfile profile, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());
        EfDeviceDirectory directory = Directory();

        bool[] accepted = await Task.WhenAll(
            Task.Run(() => directory.TryAcceptPushCounterAsync(profile.Id.Value, 42, CancellationToken.None)),
            Task.Run(() => directory.TryAcceptPushCounterAsync(profile.Id.Value, 42, CancellationToken.None)));

        Assert.Single(accepted, a => a);
        Assert.Equal(42u, (await LoadAsync(profile.Id)).HighestPushCounter);
    }

    [Fact]
    public async Task TryAcceptPushCounter_ALowerCounter_IsRefused()
    {
        (DeviceProfile profile, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());
        EfDeviceDirectory directory = Directory();

        Assert.True(await directory.TryAcceptPushCounterAsync(profile.Id.Value, 100, CancellationToken.None));
        Assert.False(await directory.TryAcceptPushCounterAsync(profile.Id.Value, 99, CancellationToken.None));
        Assert.False(await directory.TryAcceptPushCounterAsync(profile.Id.Value, 100, CancellationToken.None));
        Assert.True(await directory.TryAcceptPushCounterAsync(profile.Id.Value, 101, CancellationToken.None));
        Assert.Equal(101u, (await LoadAsync(profile.Id)).HighestPushCounter);
    }

    // A new meter's first push carries counter 0; a profile that has accepted none takes it.
    [Fact]
    public async Task TryAcceptPushCounter_FirstCounterZero_IsAccepted()
    {
        (DeviceProfile profile, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());

        Assert.Null((await LoadAsync(profile.Id)).HighestPushCounter);
        Assert.True(await Directory().TryAcceptPushCounterAsync(profile.Id.Value, 0, CancellationToken.None));
        Assert.Equal(0u, (await LoadAsync(profile.Id)).HighestPushCounter);
    }

    [Fact]
    public async Task TryAcceptPushCounter_ZeroAgain_IsRefused()
    {
        (DeviceProfile profile, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());
        EfDeviceDirectory directory = Directory();
        Assert.True(await directory.TryAcceptPushCounterAsync(profile.Id.Value, 0, CancellationToken.None));

        Assert.False(await directory.TryAcceptPushCounterAsync(profile.Id.Value, 0, CancellationToken.None));
        Assert.Equal(0u, (await LoadAsync(profile.Id)).HighestPushCounter);
    }

    [Fact]
    public async Task RecordRead_WritesACnDeviceReadOutboxRow()
    {
        (DeviceProfile profile, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());
        var readAt = new DateTimeOffset(2026, 12, 6, 10, 30, 0, TimeSpan.Zero);
        var reading = new DeviceReading(profile.LogicalDeviceName!.Value, readAt.AddSeconds(-2), "10000001", 123_456, readAt);

        await Directory().RecordReadAsync(profile.Id.Value, reading, CancellationToken.None);

        using IServiceScope scope = factory.Services.CreateScope();
        IConnectorDbContext context = scope.ServiceProvider.GetRequiredService<IConnectorDbContext>();
        List<OutboxMessage> rows = await context.Set<OutboxMessage>().AsNoTracking()
            .Where(message => message.Type == "cn.device.read.v1")
            .ToListAsync();
        OutboxMessage row = Assert.Single(rows, r => r.Content.Contains(profile.DeviceId.Value.ToString(), StringComparison.OrdinalIgnoreCase));
        Assert.Contains(profile.LogicalDeviceName.Value, row.Content, StringComparison.Ordinal);
        Assert.Contains("123456", row.Content, StringComparison.Ordinal);
        Assert.Contains("10000001", row.Content, StringComparison.Ordinal);
        Assert.Equal(readAt.UtcDateTime, row.OccurredOnUtc);
        Assert.Equal(readAt.UtcDateTime, (await LoadAsync(profile.Id)).LastReadAtUtc);
    }

    // Hosts.Connector composes the module with AddSerginWorker(..., "connector"): the read's save is stamped with the worker's
    // system identity (SystemActor.Id, the same id the outbox relay stamps), not with whoever opened the profile. The audit
    // columns hold an id, so the name "connector" itself is not recorded.
    [Fact]
    public async Task RecordRead_UnderTheConnectorWorker_StampsTheSystemActor()
    {
        (DeviceProfile profile, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());
        HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sergin:ConnectionStrings:Database"] = Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database"),
            ["Sergin:ApplicationName"] = "test",
        });
        builder.AddSerginWorker([new ConnectorModule()], "connector");
        using IHost worker = builder.Build();
        var directory = new EfDeviceDirectory(
            worker.Services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new ConnectorListenerOptions()),
            NullLogger<EfDeviceDirectory>.Instance);
        DateTimeOffset readAt = DateTimeOffset.UtcNow;

        await directory.RecordReadAsync(
            profile.Id.Value, new DeviceReading(profile.LogicalDeviceName!.Value, readAt, "10000001", 1, readAt), CancellationToken.None);

        (Guid createdBy, Guid? modifiedBy) = await AuditActorsAsync(profile.Id.Value);
        Assert.Equal(SystemActor.Id, modifiedBy);
        Assert.NotEqual(SystemActor.Id, createdBy);
    }

    // A gateway measures no energy: the event says so with a null, never with a zero.
    [Fact]
    public async Task RecordRead_WithoutEnergy_WritesANull()
    {
        (DeviceProfile profile, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());
        DateTimeOffset readAt = DateTimeOffset.UtcNow;

        await Directory().RecordReadAsync(
            profile.Id.Value, new DeviceReading(profile.LogicalDeviceName!.Value, readAt, "00000001", null, readAt), CancellationToken.None);

        using IServiceScope scope = factory.Services.CreateScope();
        List<OutboxMessage> rows = await scope.ServiceProvider.GetRequiredService<IConnectorDbContext>().Set<OutboxMessage>().AsNoTracking()
            .Where(message => message.Type == "cn.device.read.v1")
            .ToListAsync();
        OutboxMessage row = Assert.Single(rows, r => r.Content.Contains(profile.DeviceId.Value.ToString(), StringComparison.OrdinalIgnoreCase));
        using var content = JsonDocument.Parse(row.Content);
        Assert.Equal(JsonValueKind.Null, content.RootElement.GetProperty("activeEnergyImportWh").ValueKind);
    }

    [Fact]
    public async Task Endpoint_of_a_meter_behind_a_gateway_carries_its_route()
    {
        (DeviceProfile gateway, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());
        DeviceProfile meter = await SaveMeterBehindAsync(gateway.DeviceId, [0x00, 0x98, 0x9A, 0x69]);

        DeviceEndpoint? byId = await Directory().FindByProfileAsync(meter.Id.Value, CancellationToken.None);
        DeviceEndpoint? byTitle = await Directory().FindReadyAsync(meter.SystemTitle!.Value, CancellationToken.None);

        foreach (DeviceEndpoint? endpoint in new[] { byId, byTitle })
        {
            Assert.NotNull(endpoint);
            Assert.Equal(meter.LogicalDeviceName!.Value, endpoint.LogicalDeviceName);
            Assert.False(endpoint.IsGateway);
            Assert.NotNull(endpoint.Route);
            Assert.True(endpoint.Route.IsGatewayKnown);
            Assert.Equal(gateway.LogicalDeviceName!.Value, endpoint.Route.GatewayName);
            Assert.Equal(3, endpoint.Route.NetworkId);
            Assert.Equal("00989A69", Convert.ToHexString(endpoint.Route.PhysicalAddress));
        }
    }

    // The endpoint must not lose its route then: without one it would look like a meter that connects itself.
    [Fact]
    public async Task Endpoint_of_a_meter_whose_gateway_is_gone_names_no_gateway()
    {
        (DeviceProfile retired, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());
        DeviceProfile underRetired = await SaveMeterBehindAsync(retired.DeviceId, [0x01]);
        await RetireAsync(retired.Id);
        DeviceProfile underUnknown = await SaveMeterBehindAsync(new DeviceReference(Guid.CreateVersion7()), [0x01]);

        foreach (DeviceProfile meter in new[] { underRetired, underUnknown })
        {
            DeviceEndpoint? endpoint = await Directory().FindByProfileAsync(meter.Id.Value, CancellationToken.None);

            Assert.NotNull(endpoint?.Route);
            Assert.False(endpoint.Route.IsGatewayKnown);
            Assert.Empty(endpoint.Route.GatewayName);
            Assert.True(await Directory().IsBehindGatewayAsync(meter.SystemTitle!.Value, CancellationToken.None));
        }
    }

    [Fact]
    public async Task Endpoint_of_a_gateway_carries_its_limit()
    {
        DeviceProfile gateway = await SaveGatewayAsync(maxParallel: 4);

        DeviceEndpoint? endpoint = await Directory().FindByProfileAsync(gateway.Id.Value, CancellationToken.None);

        Assert.NotNull(endpoint);
        Assert.True(endpoint.IsGateway);
        Assert.Equal(4, endpoint.MaxParallelAssociations);
        Assert.Null(endpoint.Route);
    }

    [Fact]
    public async Task Meters_to_read_are_the_gateways_ready_ones_not_read_lately_oldest_first()
    {
        (DeviceProfile gateway, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());
        DeviceProfile lately = await SaveMeterBehindAsync(gateway.DeviceId, [0x01], TimeSpan.FromHours(23));
        DeviceProfile old = await SaveMeterBehindAsync(gateway.DeviceId, [0x02], TimeSpan.FromHours(25));
        DeviceProfile older = await SaveMeterBehindAsync(gateway.DeviceId, [0x03], TimeSpan.FromDays(3));
        DeviceProfile never = await SaveMeterBehindAsync(gateway.DeviceId, [0x00, 0xFF]);
        await SaveMeterBehindAsync(gateway.DeviceId, address: null);
        DeviceProfile retired = await SaveMeterBehindAsync(gateway.DeviceId, [0x05]);
        await RetireAsync(retired.Id);
        await SaveMeterBehindAsync(new DeviceReference(Guid.CreateVersion7()), [0x01]);

        IReadOnlyList<GatewayMeterToRead> due = await Directory().ListMetersToReadAsync(gateway.Id.Value, TimeSpan.FromHours(24), CancellationToken.None);
        IReadOnlyList<GatewayMeterToRead> all = await Directory().ListMetersToReadAsync(gateway.Id.Value, TimeSpan.FromHours(1), CancellationToken.None);

        Assert.Equal([never.Id.Value, older.Id.Value, old.Id.Value], due.Select(meter => meter.ProfileId));
        Assert.Equal((never.LogicalDeviceName!.Value, 3, "00FF"), (due[0].LogicalDeviceName, due[0].NetworkId, Convert.ToHexString(due[0].PhysicalAddress)));
        Assert.Equal([never.Id.Value, older.Id.Value, old.Id.Value, lately.Id.Value], all.Select(meter => meter.ProfileId));
    }

    [Fact]
    public async Task Retired_gateway_has_no_meters_to_read()
    {
        (DeviceProfile gateway, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());
        await SaveMeterBehindAsync(gateway.DeviceId, [0x01]);
        Assert.Single(await Directory().ListMetersToReadAsync(gateway.Id.Value, TimeSpan.FromHours(24), CancellationToken.None));

        await RetireAsync(gateway.Id);

        Assert.Empty(await Directory().ListMetersToReadAsync(gateway.Id.Value, TimeSpan.FromHours(24), CancellationToken.None));
    }

    [Fact]
    public async Task Pending_profile_has_no_endpoint_by_id()
    {
        (DeviceProfile ready, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());
        (DeviceProfile pending, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), master: null);
        (DeviceProfile retired, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());
        await RetireAsync(retired.Id);

        Assert.Equal(ready.Id.Value, (await Directory().FindByProfileAsync(ready.Id.Value, CancellationToken.None))?.ProfileId);
        Assert.Null(await Directory().FindByProfileAsync(pending.Id.Value, CancellationToken.None));
        Assert.Null(await Directory().FindByProfileAsync(retired.Id.Value, CancellationToken.None));
        Assert.Null(await Directory().FindByProfileAsync(Guid.CreateVersion7(), CancellationToken.None));
    }

    [Fact]
    public async Task Title_is_behind_a_gateway_for_a_live_registered_profile_only()
    {
        var gateway = new DeviceReference(Guid.CreateVersion7());
        DeviceProfile ready = await SaveMeterBehindAsync(gateway, [0x01]);
        DeviceProfile pending = await SaveMeterBehindAsync(gateway, address: null);
        DeviceProfile retired = await SaveMeterBehindAsync(gateway, [0x02]);
        await RetireAsync(retired.Id);
        (DeviceProfile direct, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());
        Assert.Equal(DeviceProfileStatus.Pending, (await LoadAsync(pending.Id)).Status);

        Assert.True(await Directory().IsBehindGatewayAsync(ready.SystemTitle!.Value, CancellationToken.None));
        Assert.True(await Directory().IsBehindGatewayAsync(pending.SystemTitle!.Value, CancellationToken.None));
        Assert.False(await Directory().IsBehindGatewayAsync(Fid2Standard.Derive(retired.LogicalDeviceName!).Value, CancellationToken.None));
        Assert.False(await Directory().IsBehindGatewayAsync(direct.SystemTitle!.Value, CancellationToken.None));
        Assert.False(await Directory().IsBehindGatewayAsync([0x01], CancellationToken.None));
    }

    [Fact]
    public async Task FindReady_InheritedKeys_ReturnsModelKeys()
    {
        DeviceKey encryption = NewKey();
        DeviceKey authentication = NewKey();
        (Guid profile, byte[] title, _) = await OpenInheritingAsync(encryption, authentication, ownEncryption: null, modelConnectionProfile: null);

        DeviceEndpoint? endpoint = await Directory().FindReadyAsync(title, CancellationToken.None);

        Assert.NotNull(endpoint);
        Assert.Equal(profile, endpoint.ProfileId);
        Assert.Equal(encryption.Value, endpoint.EncryptionKey);
        Assert.Equal(authentication.Value, endpoint.AuthenticationKey);
    }

    [Fact]
    public async Task FindReady_OwnKeyOverridesModel()
    {
        DeviceKey own = NewKey();
        DeviceKey modelAuthentication = NewKey();
        (_, byte[] title, _) = await OpenInheritingAsync(NewKey(), modelAuthentication, own, modelConnectionProfile: null);

        DeviceEndpoint? endpoint = await Directory().FindReadyAsync(title, CancellationToken.None);

        Assert.NotNull(endpoint);
        Assert.Equal(own.Value, endpoint.EncryptionKey);
        Assert.Equal(modelAuthentication.Value, endpoint.AuthenticationKey);
    }

    [Fact]
    public async Task FindReady_ConnectionProfile_OwnThenModelThenDefault()
    {
        Guid modelSettings = await CreateSettingsAsync(21, isDefault: false);
        Guid ownSettings = await CreateSettingsAsync(22, isDefault: false);
        (Guid profile, byte[] title, Guid model) = await OpenInheritingAsync(NewKey(), NewKey(), null, modelConnectionProfile: null);

        // Neither names one: the default record's.
        DeviceEndpoint? endpoint = await Directory().FindReadyAsync(title, CancellationToken.None);
        Assert.NotNull(endpoint);
        Assert.NotEqual(21, endpoint.ClientSap);
        Assert.NotEqual(22, endpoint.ClientSap);

        // The model names one.
        await ExecuteAsync("UPDATE cn.device_model_profile SET connection_profile_id = @a WHERE device_model_id = @b;", ("a", modelSettings), ("b", model));
        Assert.Equal(21, (await Directory().FindReadyAsync(title, CancellationToken.None))!.ClientSap);

        // The device names its own.
        await ExecuteAsync("UPDATE cn.device_profile SET connection_profile_id = @a WHERE id = @b;", ("a", ownSettings), ("b", profile));
        Assert.Equal(22, (await Directory().FindReadyAsync(title, CancellationToken.None))!.ClientSap);
    }

    [Fact]
    public async Task FindReady_StoredPending_ReturnsNull()
    {
        (Guid profile, byte[] title, _) = await OpenInheritingAsync(NewKey(), NewKey(), null, null);
        Assert.NotNull(await Directory().FindReadyAsync(title, CancellationToken.None));

        await ExecuteAsync("UPDATE cn.device_profile SET status = 'Pending' WHERE id = @a;", ("a", profile));

        Assert.Null(await Directory().FindReadyAsync(title, CancellationToken.None));
    }

    [Fact]
    public async Task FindReady_ModelKeysUnreadable_LogsAndRefuses()
    {
        (Guid profile, byte[] title, Guid model) = await OpenInheritingAsync(NewKey(), NewKey(), null, null);
        await ExecuteAsync("UPDATE cn.device_model_profile SET encryption_key = @a WHERE device_model_id = @b;", ("a", RandomNumberGenerator.GetBytes(64)), ("b", model));
        var logger = new RecordingLogger();

        try
        {
            Assert.Null(await Directory(logger).FindReadyAsync(title, CancellationToken.None));
        }
        finally
        {
            // The database is shared: a model profile this host cannot read would fail every later test that loads model profiles.
            await ExecuteAsync("UPDATE cn.device_model_profile SET deleted_at_utc = now(), deleted_by = created_by WHERE device_model_id = @a;", ("a", model));
        }

        (string eventName, string message) = Assert.Single(logger.Entries);
        Assert.Equal("connector.keys.unreadable", eventName);
        Assert.Contains(profile.ToString(), message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task FindReady_NoConnectionProfileAnywhere_LogsAndRefuses()
    {
        (Guid profile, byte[] title, _) = await OpenInheritingAsync(NewKey(), NewKey(), null, null);
        var logger = new RecordingLogger();

        // Capture exactly the live default(s) this test removes, so the restore touches nothing else.
        Guid[] defaults;
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            defaults = [.. await scope.ServiceProvider.GetRequiredService<IConnectorDbContext>().Set<ConnectionProfile>()
                .Where(s => s.IsDefault).Select(s => s.Id.Value).ToListAsync()];
        }

        foreach (Guid id in defaults)
        {
            await ExecuteAsync("UPDATE cn.connection_profile SET deleted_at_utc = now(), deleted_by = created_by WHERE id = @a;", ("a", id));
        }

        try
        {
            Assert.Null(await Directory(logger).FindReadyAsync(title, CancellationToken.None));
        }
        finally
        {
            foreach (Guid id in defaults)
            {
                await ExecuteAsync("UPDATE cn.connection_profile SET deleted_at_utc = NULL, deleted_by = NULL WHERE id = @a;", ("a", id));
            }
        }

        (string eventName, string message) = Assert.Single(logger.Entries);
        Assert.Equal("connector.connection-profile.missing", eventName);
        Assert.Contains(profile.ToString(), message, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<(Guid Profile, byte[] Title, Guid Model)> OpenInheritingAsync(
        DeviceKey modelEncryption, DeviceKey modelAuthentication, DeviceKey? ownEncryption, Guid? modelConnectionProfile)
    {
        await EnsureDefaultConnectionProfileAsync();
        using IServiceScope scope = factory.Services.CreateScope();
        var modelId = new DeviceModelReference(Guid.CreateVersion7());
        var model = DeviceModelProfile.Open(modelId, DeviceStandardCode.Generic);
        model.SetDefaultKeys(modelEncryption, modelAuthentication, NewKey());
        if (modelConnectionProfile is not null)
        {
            model.Update(DeviceStandardCode.Generic, new ConnectionProfileId(modelConnectionProfile.Value));
        }

        scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().Insert(model);
        var name = new LogicalDeviceName(UniqueName());
        var profile = DeviceProfile.Open(new DeviceReference(Guid.CreateVersion7()), modelId, name);
        profile.EnterSystemTitle(Fid2Standard.Derive(name));
        if (ownEncryption is not null)
        {
            profile.SetKeys(ownEncryption, null, null, model);
        }

        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();

        Assert.Equal(DeviceProfileStatus.Ready, (await LoadAsync(profile.Id)).Status);
        return (profile.Id.Value, profile.SystemTitle!.Value, modelId.Value);
    }

    // Other tests clear the default and leave it so: a device that names no connection profile needs one to exist.
    private async Task EnsureDefaultConnectionProfileAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        if (!await scope.ServiceProvider.GetRequiredService<IConnectorDbContext>().Set<ConnectionProfile>().AnyAsync(s => s.IsDefault))
        {
            await CreateSettingsAsync(7, isDefault: true);
        }
    }

    private async Task<Guid> CreateSettingsAsync(ushort clientSap, bool isDefault, int maxParallel = 1)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<CreateConnectionProfileCommandResponse> settings = await dispatcher.SendAsync(new CreateConnectionProfileCommand(
            new ConnectionProfileName($"profile-{Guid.CreateVersion7()}"), new ClientSap(clientSap), new ClientSystemTitle("SRGHES01"),
            new SecurityPolicy(3), new TimeoutSeconds(45), new MaxPduSize(1024), isDefault, maxParallel));
        Assert.False(settings.IsError, settings.IsError ? settings.FirstError.Description : string.Empty);
        return settings.Value.Id;
    }

    private async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
#pragma warning disable CA2100, S2077 // test-only SQL written in this file; every value is a parameter
        command.CommandText = sql;
#pragma warning restore CA2100, S2077
        foreach ((string name, object value) in parameters)
        {
            DbParameter parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        await command.ExecuteNonQueryAsync();
    }

    private sealed class RecordingLogger : ILogger<EfDeviceDirectory>
    {
        public List<(string EventName, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((eventId.Name ?? string.Empty, formatter(state, exception)));
    }

    private EfDeviceDirectory Directory(ILogger<EfDeviceDirectory>? logger = null) => new(
        factory.Services.GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new ConnectorListenerOptions()),
        logger ?? NullLogger<EfDeviceDirectory>.Instance);

    private static DeviceKey NewKey() => new(RandomNumberGenerator.GetBytes(DeviceKey.Length));

    private static string UniqueName() => $"SRG00107{RandomNumberGenerator.GetInt32(10_000_000, 100_000_000)}";

    private async Task<(DeviceProfile Profile, Guid SettingsId)> SaveProfileAsync(string name, DeviceKey encryption, DeviceKey authentication, DeviceKey? master)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<CreateConnectionProfileCommandResponse> settings = await dispatcher.SendAsync(new CreateConnectionProfileCommand(
            new ConnectionProfileName($"profile-{Guid.CreateVersion7()}"), new ClientSap(7), new ClientSystemTitle("SRGHES01"),
            new SecurityPolicy(3), new TimeoutSeconds(45), new MaxPduSize(1024), IsDefault: false));
        Assert.False(settings.IsError, settings.IsError ? settings.FirstError.Description : string.Empty);

        var logicalName = new LogicalDeviceName(name);
        var profile = DeviceProfile.Open(new DeviceReference(Guid.CreateVersion7()), deviceModelId: null, logicalName);
        profile.UseConnectionProfile(new ConnectionProfileId(settings.Value.Id));

        // No model profile, so the Generic standard: its title is entered, here the one FID2 would derive.
        profile.EnterSystemTitle(Fid2Standard.Derive(logicalName));
        profile.SetKeys(encryption, authentication, master, model: null);

        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();

        return (profile, settings.Value.Id);
    }

    /// <summary>A meter with its own keys under <paramref name="gateway"/>, on network 3; without an address it is Pending.</summary>
    private async Task<DeviceProfile> SaveMeterBehindAsync(DeviceReference gateway, byte[]? address, TimeSpan? lastRead = null)
    {
        await EnsureDefaultConnectionProfileAsync();
        var name = new LogicalDeviceName(UniqueName());
        var profile = DeviceProfile.Open(new DeviceReference(Guid.CreateVersion7()), deviceModelId: null, name);
        profile.EnterSystemTitle(Fid2Standard.Derive(name));
        profile.SetKeys(NewKey(), NewKey(), NewKey(), model: null);
        profile.ApplyGateway(gateway, DateTime.UtcNow);
        if (address is not null)
        {
            profile.SetGatewayAddress(new GatewayNetworkId(3), new GatewayPhysicalAddress(address));
        }

        if (lastRead is { } ago)
        {
            DateTime readAt = DateTime.UtcNow - ago;
            profile.RecordRead(new DeviceReadValues(readAt, "10000001", 1), readAt);
        }

        using IServiceScope scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();

        return profile;
    }

    /// <summary>A gateway: its model's copy is of the gateway kind, and it names a connection profile with the limit.</summary>
    private async Task<DeviceProfile> SaveGatewayAsync(int maxParallel)
    {
        Guid settings = await CreateSettingsAsync(7, isDefault: false, maxParallel);
        var modelId = new DeviceModelReference(Guid.CreateVersion7());
        var name = new LogicalDeviceName(UniqueName());
        var profile = DeviceProfile.Open(new DeviceReference(Guid.CreateVersion7()), modelId, name);
        profile.UseConnectionProfile(new ConnectionProfileId(settings));
        profile.EnterSystemTitle(Fid2Standard.Derive(name));
        profile.SetKeys(NewKey(), NewKey(), NewKey(), model: null);

        using IServiceScope scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IConnectorDbContext>().Set<DeviceModel>()
            .Add(DeviceModel.Record(modelId, $"DCU {modelId.Value}", new ManufacturerReference(Guid.CreateVersion7()), DateTime.UtcNow, DeviceKind.Gateway));
        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();

        return profile;
    }

    private async Task RetireAsync(DeviceProfileId id)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
        profiles.Remove((await profiles.GetAsync(id))!);
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();
    }

    private async Task<DeviceProfile> LoadAsync(DeviceProfileId id)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        DeviceProfile? profile = await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetAsync(id);
        Assert.NotNull(profile);
        return profile;
    }

    private async Task<(Guid CreatedBy, Guid? ModifiedBy)> AuditActorsAsync(Guid id)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT created_by, modified_by FROM cn.device_profile WHERE id = @id;";
        DbParameter idParameter = command.CreateParameter();
        idParameter.ParameterName = "id";
        idParameter.Value = id;
        command.Parameters.Add(idParameter);
        await using DbDataReader reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        return (reader.GetGuid(0), await reader.IsDBNullAsync(1) ? null : reader.GetGuid(1));
    }

    private async Task OverwriteEncryptionKeyAsync(Guid id, byte[] value)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "UPDATE cn.device_profile SET encryption_key = @value WHERE id = @id;";
        DbParameter idParameter = command.CreateParameter();
        idParameter.ParameterName = "id";
        idParameter.Value = id;
        command.Parameters.Add(idParameter);
        DbParameter valueParameter = command.CreateParameter();
        valueParameter.ParameterName = "value";
        valueParameter.Value = value;
        command.Parameters.Add(valueParameter);
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }
}
