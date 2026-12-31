using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceCommunication;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The listener's view of the device profiles in <c>dc</c>: a Ready profile by its system title with its keys in clear and its
/// settings; nothing for a Pending or retired profile or one whose keys cannot be unprotected; a push counter accepted only
/// above the highest one, by one atomic update; and a read recorded as a <c>dc.device.read.v1</c> outbox row.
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
        IDeviceCommunicationDbContext context = scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>();
        List<OutboxMessage> rows = await context.Set<OutboxMessage>().AsNoTracking()
            .Where(message => message.Type == "dc.device.read.v1")
            .ToListAsync();
        OutboxMessage row = Assert.Single(rows, r => r.Content.Contains(profile.DeviceId.Value.ToString(), StringComparison.OrdinalIgnoreCase));
        Assert.Contains(profile.LogicalDeviceName.Value, row.Content, StringComparison.Ordinal);
        Assert.Contains("123456", row.Content, StringComparison.Ordinal);
        Assert.Contains("10000001", row.Content, StringComparison.Ordinal);
        Assert.Equal(readAt.UtcDateTime, row.OccurredOnUtc);
        Assert.Equal(readAt.UtcDateTime, (await LoadAsync(profile.Id)).LastReadAtUtc);
    }

    // Hosts.DeviceCommunication.Connector composes the module with AddSerginWorker(..., "connector"): the read's save is stamped with the worker's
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
        builder.AddSerginWorker([new DeviceCommunicationModule()], "connector");
        using IHost worker = builder.Build();
        var directory = new EfDeviceDirectory(
            worker.Services.GetRequiredService<IServiceScopeFactory>(),
            TestStandards.Registry,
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
        List<OutboxMessage> rows = await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>().Set<OutboxMessage>().AsNoTracking()
            .Where(message => message.Type == "dc.device.read.v1")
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

    // Its gateway may stand in another zone.
    [Fact]
    public async Task Endpoint_carries_the_time_zone_of_the_devices_own_connection_profile()
    {
        (DeviceProfile dcu, _) = await SaveGoldcardAsync(zone: "Asia/Tokyo");
        DeviceProfile meter = await SaveMeterBehindGoldcardAsync(dcu.DeviceId, zone: "Asia/Tehran");
        DeviceProfile without = await SaveMeterBehindGoldcardAsync(dcu.DeviceId, address: "175800006422");

        var zones = new List<string?>();
        foreach (DeviceProfile profile in new[] { dcu, meter, without })
        {
            zones.Add((await Directory().FindByProfileAsync(profile.Id.Value, CancellationToken.None))!.ClockTimeZone);
        }

        Assert.Equal(["Asia/Tokyo", "Asia/Tehran", null], zones);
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
        await ExecuteAsync("UPDATE dc.device_model_profile SET connection_profile_id = @a WHERE device_model_id = @b;", ("a", modelSettings), ("b", model));
        Assert.Equal(21, (await Directory().FindReadyAsync(title, CancellationToken.None))!.ClientSap);

        // The device names its own.
        await ExecuteAsync("UPDATE dc.device_profile SET connection_profile_id = @a WHERE id = @b;", ("a", ownSettings), ("b", profile));
        Assert.Equal(22, (await Directory().FindReadyAsync(title, CancellationToken.None))!.ClientSap);
    }

    [Fact]
    public async Task FindReady_StoredPending_ReturnsNull()
    {
        (Guid profile, byte[] title, _) = await OpenInheritingAsync(NewKey(), NewKey(), null, null);
        Assert.NotNull(await Directory().FindReadyAsync(title, CancellationToken.None));

        await ExecuteAsync("UPDATE dc.device_profile SET status = 'Pending' WHERE id = @a;", ("a", profile));

        Assert.Null(await Directory().FindReadyAsync(title, CancellationToken.None));
    }

    [Fact]
    public async Task FindReady_ModelKeysUnreadable_LogsAndRefuses()
    {
        (Guid profile, byte[] title, Guid model) = await OpenInheritingAsync(NewKey(), NewKey(), null, null);
        await ExecuteAsync("UPDATE dc.device_model_profile SET encryption_key = @a WHERE device_model_id = @b;", ("a", RandomNumberGenerator.GetBytes(64)), ("b", model));
        var logger = new RecordingLogger();

        try
        {
            Assert.Null(await Directory(logger).FindReadyAsync(title, CancellationToken.None));
        }
        finally
        {
            // The database is shared: a model profile this host cannot read would fail every later test that loads model profiles.
            await ExecuteAsync("UPDATE dc.device_model_profile SET deleted_at_utc = now(), deleted_by = created_by WHERE device_model_id = @a;", ("a", model));
        }

        (string eventName, string message) = Assert.Single(logger.Entries);
        Assert.Equal("device-communication.keys.unreadable", eventName);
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
            defaults = [.. await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>().Set<ConnectionProfile>()
                .Where(s => s.IsDefault).Select(s => s.Id.Value).ToListAsync()];
        }

        foreach (Guid id in defaults)
        {
            await ExecuteAsync("UPDATE dc.connection_profile SET deleted_at_utc = now(), deleted_by = created_by WHERE id = @a;", ("a", id));
        }

        try
        {
            Assert.Null(await Directory(logger).FindReadyAsync(title, CancellationToken.None));
        }
        finally
        {
            foreach (Guid id in defaults)
            {
                await ExecuteAsync("UPDATE dc.connection_profile SET deleted_at_utc = NULL, deleted_by = NULL WHERE id = @a;", ("a", id));
            }
        }

        (string eventName, string message) = Assert.Single(logger.Entries);
        Assert.Equal("device-communication.connection-profile.missing", eventName);
        Assert.Contains(profile.ToString(), message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Dcu_is_found_by_exact_name_with_its_password()
    {
        (DeviceProfile own, _) = await SaveGoldcardAsync(ownPassword: "own-secret");
        (DeviceProfile inheriting, _) = await SaveGoldcardAsync();
        (DeviceProfile retired, _) = await SaveGoldcardAsync();
        await RetireAsync(retired.Id);
        (DeviceProfile pending, _) = await SaveGoldcardAsync(modelPassword: null);
        (DeviceProfile fid2, _) = await SaveProfileAsync(UniqueName(), NewKey(), NewKey(), NewKey());

        DeviceEndpoint? endpoint = await FindByNameAsync(own.LogicalDeviceName!.Value);

        Assert.NotNull(endpoint);
        Assert.Equal((own.Id.Value, own.LogicalDeviceName.Value), (endpoint.ProfileId, endpoint.LogicalDeviceName));
        Assert.Equal("own-secret", PasswordOf(endpoint));
        Assert.Empty(endpoint.EncryptionKey);
        Assert.Empty(endpoint.AuthenticationKey);
        Assert.Equal((21, "0-0:96.1.9.255"), (endpoint.ClientSap, endpoint.FirmwareObis));
        Assert.Null(endpoint.Route);
        Assert.Equal(GoldcardModelPassword, PasswordOf(await FindByNameAsync(inheriting.LogicalDeviceName!.Value)));
        Assert.Equal("own-secret", PasswordOf(await Directory().FindByProfileAsync(own.Id.Value, CancellationToken.None)));
        Assert.Null(await FindByNameAsync(own.LogicalDeviceName.Value.ToLowerInvariant()));
        Assert.Null(await FindByNameAsync(retired.LogicalDeviceName!.Value));
        Assert.Null(await FindByNameAsync(pending.LogicalDeviceName!.Value));
        Assert.Null(await FindByNameAsync(fid2.LogicalDeviceName!.Value));
    }

    // It would otherwise carry its own password with the route of another gateway.
    [Fact]
    public async Task Goldcard_dcu_under_a_gateway_has_no_endpoint()
    {
        DeviceProfile gateway = await SaveGatewayAsync(maxParallel: 1);
        (DeviceProfile dcu, _) = await SaveGoldcardAsync(prepare: profile =>
        {
            profile.ApplyGateway(gateway.DeviceId, DateTime.UtcNow);
            profile.SetGatewayAddress(new GatewayNetworkId(0), new GatewayPhysicalAddress([0x01]));
        });

        Assert.Null(await Directory().FindByProfileAsync(dcu.Id.Value, CancellationToken.None));
        Assert.Null(await FindByNameAsync(dcu.LogicalDeviceName!.Value));
    }

    // The copy of the model has not arrived, and still the DCU is a gateway: no meter follows its standard.
    [Fact]
    public async Task Limit_is_1_whatever_the_profile_says()
    {
        (DeviceProfile dcu, _) = await SaveGoldcardAsync(maxParallel: 4);

        DeviceEndpoint? endpoint = await FindByNameAsync(dcu.LogicalDeviceName!.Value);

        Assert.NotNull(endpoint);
        Assert.True(endpoint.IsGateway);
        Assert.Equal(1, endpoint.MaxParallelAssociations);
    }

    [Fact]
    public async Task Meter_endpoint_has_the_dcus_password_and_sap_and_its_own_timeout()
    {
        (DeviceProfile dcu, _) = await SaveGoldcardAsync(ownPassword: "own-secret");
        DeviceProfile meter = await SaveMeterBehindGoldcardAsync(dcu.DeviceId, clientSap: 22, timeoutSeconds: 90);

        DeviceEndpoint? endpoint = await Directory().FindByProfileAsync(meter.Id.Value, CancellationToken.None);

        Assert.NotNull(endpoint);
        Assert.Equal(meter.LogicalDeviceName!.Value, endpoint.LogicalDeviceName);
        Assert.Equal("own-secret", PasswordOf(endpoint));
        Assert.Equal(21, endpoint.ClientSap);
        Assert.Equal(TimeSpan.FromSeconds(90), endpoint.ResponseTimeout);
        Assert.Empty(endpoint.EncryptionKey);
        Assert.Empty(endpoint.AuthenticationKey);
        Assert.False(endpoint.IsGateway);
        Assert.Equal("1-0:0.2.0.255", endpoint.FirmwareObis);
        Assert.NotNull(endpoint.Route);
        Assert.Equal((dcu.LogicalDeviceName!.Value, 0, "175800006421"),
            (endpoint.Route.GatewayName, endpoint.Route.NetworkId, Encoding.ASCII.GetString(endpoint.Route.PhysicalAddress)));

        // It is reached through its DCU only.
        Assert.Null(await FindByNameAsync(meter.LogicalDeviceName.Value));
    }

    // The save that clears a DCU's password leaves its meters Ready: they lack nothing of their own.
    [Fact]
    public async Task Meter_is_not_usable_when_its_dcu_has_no_password()
    {
        (DeviceProfile dcu, DeviceModelReference model) = await SaveGoldcardAsync();
        DeviceProfile meter = await SaveMeterBehindGoldcardAsync(dcu.DeviceId);
        Assert.NotNull(await Directory().FindByProfileAsync(meter.Id.Value, CancellationToken.None));

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            (await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().GetByModelAsync(model))!.ClearDefaultPassword();
            await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
        }

        Assert.Equal(DeviceProfileStatus.Ready, (await LoadAsync(meter.Id)).Status);
        Assert.Null(await Directory().FindByProfileAsync(meter.Id.Value, CancellationToken.None));
        Assert.Null(await FindByNameAsync(dcu.LogicalDeviceName!.Value));
    }

    // It has no keys of its own, but it is still told apart: the request then fails with the gateway as its reason.
    [Fact]
    public async Task Endpoint_of_a_meter_whose_goldcard_dcu_is_gone_names_no_gateway()
    {
        (DeviceProfile dcu, _) = await SaveGoldcardAsync();
        DeviceProfile meter = await SaveMeterBehindGoldcardAsync(dcu.DeviceId);
        await RetireAsync(dcu.Id);
        Assert.Equal(DeviceProfileStatus.Ready, (await LoadAsync(meter.Id)).Status);

        DeviceEndpoint? endpoint = await Directory().FindByProfileAsync(meter.Id.Value, CancellationToken.None);

        Assert.NotNull(endpoint?.Route);
        Assert.False(endpoint.Route.IsGatewayKnown);
        Assert.Null(endpoint.Password);
        Assert.Empty(endpoint.EncryptionKey);
        Assert.Empty(endpoint.AuthenticationKey);
    }

    // Its model was switched to Goldcard; what it had under FID2 is kept, hidden. A push on the first listener must not revive it.
    [Fact]
    public async Task Goldcard_profile_with_an_old_title_is_not_found_by_title()
    {
        var name = new LogicalDeviceName(UniqueName());
        SystemTitle title = Fid2Standard.Derive(name);
        (DeviceProfile dcu, _) = await SaveGoldcardAsync(name: name, prepare: profile =>
        {
            profile.EnterSystemTitle(title);
            profile.SetKeys(NewKey(), NewKey(), NewKey(), model: null);
        });
        Assert.Equal((DeviceProfileStatus.Ready, title), (dcu.Status, dcu.SystemTitle));

        Assert.Null(await Directory().FindReadyAsync(title.Value, CancellationToken.None));
        Assert.NotNull(await FindByNameAsync(name.Value));
    }

    // Also a meter under a DCU whose own row cannot be read: only the DCU's name was ever needed.
    [Fact]
    public async Task Fid2_endpoints_are_unchanged()
    {
        DeviceProfile gateway = await SaveGatewayAsync(maxParallel: 4);
        DeviceProfile meter = await SaveMeterBehindAsync(gateway.DeviceId, [0x01]);
        await OverwriteEncryptionKeyAsync(gateway.Id.Value, RandomNumberGenerator.GetBytes(64));

        DeviceEndpoint? endpoint = await Directory().FindByProfileAsync(meter.Id.Value, CancellationToken.None);

        Assert.NotNull(endpoint);
        Assert.Null(endpoint.Password);
        Assert.Equal((DeviceKey.Length, DeviceKey.Length), (endpoint.EncryptionKey.Length, endpoint.AuthenticationKey.Length));
        Assert.Equal(gateway.LogicalDeviceName!.Value, endpoint.Route?.GatewayName);
        Assert.Null(await FindByNameAsync(meter.LogicalDeviceName!.Value));
    }

    private const string GoldcardModelPassword = "model-secret";

    private Task<DeviceEndpoint?> FindByNameAsync(string name) => Directory().FindReadyByNameAsync(name, CancellationToken.None);

    private static string? PasswordOf(DeviceEndpoint? endpoint) => endpoint?.Password is { } password ? Encoding.ASCII.GetString(password) : null;

    /// <summary>A Goldcard DCU as stored, with client SAP 21, on a model of its own whose copy has not arrived.</summary>
    private async Task<(DeviceProfile Profile, DeviceModelReference Model)> SaveGoldcardAsync(
        string? ownPassword = null, string? modelPassword = GoldcardModelPassword, int maxParallel = 1, LogicalDeviceName? name = null,
        Action<DeviceProfile>? prepare = null, string? zone = null)
    {
        Guid settings = await CreateSettingsAsync(21, isDefault: false, maxParallel, zone: zone);
        var modelId = new DeviceModelReference(Guid.CreateVersion7());
        var model = DeviceModelProfile.Open(modelId, GoldcardDcuStandard.StandardCode);
        if (modelPassword is not null)
        {
            model.SetDefaultPassword(new DevicePassword(modelPassword));
        }

        var profile = DeviceProfile.Open(
            new DeviceReference(Guid.CreateVersion7()), modelId,
            name ?? new LogicalDeviceName($"GCED{RandomNumberGenerator.GetInt32(10_000_000, 100_000_000)}"));
        profile.UseConnectionProfile(new ConnectionProfileId(settings));
        if (ownPassword is not null)
        {
            profile.SetPassword(new DevicePassword(ownPassword));
        }

        prepare?.Invoke(profile);

        // The model first: the device is judged by it.
        await InsertAsync(services => services.GetRequiredService<IDeviceModelProfileRepository>().Insert(model));
        await InsertAsync(services => services.GetRequiredService<IDeviceProfileRepository>().Insert(profile));

        return (await LoadAsync(profile.Id), modelId);
    }

    /// <summary>A meter without keys at address 175800006421 under a Goldcard DCU, with a connection profile of its own.</summary>
    private async Task<DeviceProfile> SaveMeterBehindGoldcardAsync(DeviceReference gateway, ushort clientSap = 7, int timeoutSeconds = 45, string? zone = null, string address = "175800006421")
    {
        Guid settings = await CreateSettingsAsync(clientSap, isDefault: false, timeoutSeconds: timeoutSeconds, zone: zone);
        var profile = DeviceProfile.Open(new DeviceReference(Guid.CreateVersion7()), deviceModelId: null, new LogicalDeviceName(UniqueName()));
        profile.UseConnectionProfile(new ConnectionProfileId(settings));
        profile.ApplyGateway(gateway, DateTime.UtcNow);
        profile.SetGatewayAddress(new GatewayNetworkId(0), new GatewayPhysicalAddress(Encoding.ASCII.GetBytes(address)));
        await InsertAsync(services => services.GetRequiredService<IDeviceProfileRepository>().Insert(profile));

        return await LoadAsync(profile.Id);
    }

    private async Task InsertAsync(Action<IServiceProvider> insert)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        insert(scope.ServiceProvider);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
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
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

        Assert.Equal(DeviceProfileStatus.Ready, (await LoadAsync(profile.Id)).Status);
        return (profile.Id.Value, profile.SystemTitle!.Value, modelId.Value);
    }

    // Other tests clear the default and leave it so: a device that names no connection profile needs one to exist.
    private async Task EnsureDefaultConnectionProfileAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        if (!await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>().Set<ConnectionProfile>().AnyAsync(s => s.IsDefault))
        {
            await CreateSettingsAsync(7, isDefault: true);
        }
    }

    private async Task<Guid> CreateSettingsAsync(ushort clientSap, bool isDefault, int maxParallel = 1, int timeoutSeconds = 45, string? zone = null)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<CreateConnectionProfileCommandResponse> settings = await dispatcher.SendAsync(new CreateConnectionProfileCommand(
            new ConnectionProfileName($"profile-{Guid.CreateVersion7()}"), new ClientSap(clientSap), new ClientSystemTitle("SRGHES01"),
            new SecurityPolicy(3), new TimeoutSeconds(timeoutSeconds), new MaxPduSize(1024), isDefault, maxParallel, zone));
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
        TestStandards.Registry,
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
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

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
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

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
        scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>().Set<DeviceModel>()
            .Add(DeviceModel.Record(modelId, $"DCU {modelId.Value}", new ManufacturerReference(Guid.CreateVersion7()), DateTime.UtcNow, DeviceKind.Gateway));
        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

        return profile;
    }

    private async Task RetireAsync(DeviceProfileId id)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
        profiles.Remove((await profiles.GetAsync(id))!);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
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
        command.CommandText = "SELECT created_by, modified_by FROM dc.device_profile WHERE id = @id;";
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
        command.CommandText = "UPDATE dc.device_profile SET encryption_key = @value WHERE id = @id;";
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
