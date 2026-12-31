using System.Security.Cryptography;
using ErrorOr;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetGatewayAddress;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.RegisterUnderGateway;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Commands.Add;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Devices;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.MeterMinder.IntegrationTests.All.Lists;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;
using DcDeviceKind = Sergin.MeterMinder.DeviceCommunication.Domain.Devices.DeviceKind;
using DcDeviceKindNames = Sergin.MeterMinder.DeviceCommunication.Domain.Devices.DeviceKindNames;
using DcDeviceModel = Sergin.MeterMinder.DeviceCommunication.Domain.Devices.DeviceModel;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// Device Communication's copy of a meter's link to its gateway, from DeviceManagement's event and from Sync, and the address the
/// Connector holds for the meter under that gateway: a meter under a gateway is Pending until it has one. Most tests name a
/// gateway the Connector has never seen, which must not matter.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceProfileGatewayTests(SerginWebApiFactory<Program> factory)
{
    private const string AddressA = "0A0B0C01";
    private const string AddressB = "0A0B0C02";

    private readonly DateTime t0 = DateTime.UtcNow;
    private readonly DeviceProfileCommandTests commands = new(factory);
    private readonly CosemCommandValidationTests devices = new(factory);
    private readonly DeviceManagementCopyTests copy = new(factory);

    [Fact]
    public async Task Link_event_sets_gateway_and_makes_profile_pending()
    {
        (Guid profile, Guid device) = await devices.ReadyProfileAsync();
        var gateway = Guid.CreateVersion7();

        await LinkAsync(device, gateway, t0);

        DeviceProfile stored = await commands.LoadAsync(profile);
        Assert.Equal(gateway, stored.GatewayDeviceId?.Value);
        Assert.Equal(DeviceProfileStatus.Pending, stored.Status);
        Assert.Equal(DeviceProfilePendingReason.NoGatewayAddress, stored.PendingReason);
    }

    [Fact]
    public async Task Link_event_for_a_device_with_no_profile_is_dropped()
    {
        var device = Guid.CreateVersion7();

        await LinkAsync(device, Guid.CreateVersion7(), t0);

        using IServiceScope scope = factory.Services.CreateScope();
        Assert.Null(await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetByDeviceAsync(new DeviceReference(device)));
    }

    [Fact]
    public async Task Older_link_event_changes_nothing()
    {
        (Guid profile, Guid device) = await devices.ReadyProfileAsync();
        var gateway = Guid.CreateVersion7();
        await LinkAsync(device, gateway, t0);
        await SetAddressAsync(profile, 0, AddressA);

        await LinkAsync(device, Guid.CreateVersion7(), t0.AddSeconds(-1));
        await LinkAsync(device, null, t0);

        DeviceProfile stored = await commands.LoadAsync(profile);
        Assert.Equal(gateway, stored.GatewayDeviceId?.Value);
        Assert.Equal(AddressA, stored.GatewayPhysicalAddress?.ToString());
        Assert.Equal(DeviceProfileStatus.Ready, stored.Status);
    }

    [Fact]
    public async Task Setting_the_address_makes_it_ready()
    {
        (Guid profile, _) = await MeterUnderAsync(Guid.CreateVersion7());

        await SetAddressAsync(profile, 7, " 0a 0B 0c 01 ");

        DeviceProfile stored = await commands.LoadAsync(profile);
        Assert.Equal(new GatewayNetworkId(7), stored.GatewayNetworkId);
        Assert.Equal(new GatewayPhysicalAddress([0x0A, 0x0B, 0x0C, 0x01]), stored.GatewayPhysicalAddress);
        Assert.Equal(DeviceProfileStatus.Ready, stored.Status);
        Assert.Null(stored.PendingReason);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Changing_or_clearing_the_gateway_clears_the_address(bool toAnother)
    {
        (Guid profile, Guid device) = await MeterUnderAsync(Guid.CreateVersion7());
        await SetAddressAsync(profile, 0, AddressA);
        Guid? next = toAnother ? Guid.CreateVersion7() : null;

        await LinkAsync(device, next, t0.AddSeconds(1));

        DeviceProfile stored = await commands.LoadAsync(profile);
        Assert.Equal(next, stored.GatewayDeviceId?.Value);
        Assert.Null(stored.GatewayNetworkId);
        Assert.Null(stored.GatewayPhysicalAddress);
        Assert.Equal(toAnother ? DeviceProfilePendingReason.NoGatewayAddress : null, stored.PendingReason);
        Assert.Equal(toAnother ? DeviceProfileStatus.Pending : DeviceProfileStatus.Ready, stored.Status);
    }

    [Fact]
    public async Task Repeated_link_to_the_same_gateway_keeps_the_address()
    {
        var gateway = Guid.CreateVersion7();
        (Guid profile, Guid device) = await MeterUnderAsync(gateway);
        await SetAddressAsync(profile, 0, AddressA);

        await LinkAsync(device, gateway, t0.AddSeconds(1));

        DeviceProfile stored = await commands.LoadAsync(profile);
        Assert.Equal(AddressA, stored.GatewayPhysicalAddress?.ToString());
        Assert.Equal(DeviceProfileStatus.Ready, stored.Status);
    }

    [Fact]
    public async Task Missing_key_is_reported_before_missing_address()
    {
        Guid device = await commands.ReachableDeviceAsync();
        Guid profile = await commands.OpenProfileAsync(new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name()), device);

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            DeviceProfile tracked =
                (await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetAsync(new DeviceProfileId(profile)))!;
            tracked.EnterSystemTitle(new SystemTitle(RandomNumberGenerator.GetBytes(SystemTitle.Length)));
            await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
        }

        await LinkAsync(device, Guid.CreateVersion7(), t0);
        Assert.Equal(DeviceProfilePendingReason.KeyMissing, (await commands.LoadAsync(profile)).PendingReason);

        await commands.SetKeysAsync(
            profile, DeviceProfileCommandTests.KeyA, DeviceProfileCommandTests.KeyB, DeviceProfileCommandTests.KeyC);
        Assert.Equal(DeviceProfilePendingReason.NoGatewayAddress, (await commands.LoadAsync(profile)).PendingReason);
    }

    [Fact]
    public async Task Address_is_unique_per_gateway_and_network()
    {
        var gateway = Guid.CreateVersion7();
        (Guid first, Guid firstDevice) = await MeterUnderAsync(gateway);
        (Guid second, _) = await MeterUnderAsync(gateway);
        (Guid elsewhere, _) = await MeterUnderAsync(Guid.CreateVersion7());
        await SetAddressAsync(first, 0, AddressA);

        AssertAddressTaken(await TrySetAddressAsync(second, 0, AddressA));

        // The same address on another network, or under another gateway, is another meter; and a meter's own is no duplicate.
        await SetAddressAsync(second, 1, AddressA);
        await SetAddressAsync(elsewhere, 0, AddressA);
        await SetAddressAsync(first, 0, AddressA);

        // The address is free again once its meter is gone.
        await copy.DeliverAsync("dm.device.deleted.v1", new DeviceDeletedIntegrationEvent(Guid.CreateVersion7(), t0.AddSeconds(1), firstDevice));
        await SetAddressAsync(second, 0, AddressA);
    }

    // The validator's lookup passes and another meter takes the address before the save: the index refuses it.
    [Fact]
    public async Task Address_taken_during_the_save_is_a_validation_error_naming_it()
    {
        var gateway = Guid.CreateVersion7();
        (Guid first, _) = await MeterUnderAsync(gateway);
        (Guid second, _) = await MeterUnderAsync(gateway);
        Func<Task>? race = () => SetAddressAsync(first, 0, AddressA);

        await using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<IDeviceCommunicationUnitOfWork>(provider => new RacingUnitOfWork(
                (IDeviceCommunicationUnitOfWork)provider.GetRequiredService<IDeviceCommunicationDbContext>(),
                () => Interlocked.Exchange(ref race, null)?.Invoke() ?? Task.CompletedTask))));

        ErrorOr<SetGatewayAddressCommandResponse> sent = await TrySetAddressAsync(second, 0, AddressA, services: host.Services);

        Assert.Null(race);
        AssertAddressTaken(sent);
        Assert.Null((await commands.LoadAsync(second)).GatewayPhysicalAddress);
        await SetAddressAsync(second, 0, AddressB);
    }

    [Fact]
    public async Task Address_for_a_direct_meter_is_refused()
    {
        (Guid profile, _) = await devices.ReadyProfileAsync();

        ErrorOr<SetGatewayAddressCommandResponse> sent = await TrySetAddressAsync(profile, 0, AddressA);

        Error error = Assert.Single(sent.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(DeviceProfileTexts.NotUnderGateway.Default, error.Description);
        Assert.Null((await commands.LoadAsync(profile)).GatewayPhysicalAddress);
    }

    [Fact]
    public async Task Bad_hex_and_33_bytes_are_refused()
    {
        (Guid profile, _) = await MeterUnderAsync(Guid.CreateVersion7());

        foreach (string hex in new[] { string.Empty, "  ", "ABC", "0G", "0x01", new string('A', (GatewayPhysicalAddress.MaxLength + 1) * 2) })
        {
            ErrorOr<SetGatewayAddressCommandResponse> sent = await TrySetAddressAsync(profile, 0, hex);

            Assert.True(sent.IsError, hex);
            Error error = Assert.Single(sent.Errors);
            Assert.Equal(ErrorType.Validation, error.Type);
            Assert.Equal(nameof(SetGatewayAddressCommand.PhysicalAddressHex), error.Code);
            Assert.Equal(DeviceProfileTexts.GatewayAddressFormat.Default, error.Description);
        }

        await SetAddressAsync(profile, byte.MaxValue, new string('A', GatewayPhysicalAddress.MaxLength * 2));
    }

    [Fact]
    public async Task Caller_without_the_right_on_the_device_scope_is_refused()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await devices.ProfileOnDeviceAsync(tree.Feeder1);
        await LinkAsync(device, Guid.CreateVersion7(), t0);
        TestCaller elsewhere = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        Guid role = await tree.CreateRoleAsync(
            tree.South, $"address-{Guid.CreateVersion7():N}"[..20], inheritable: true, DeviceProfilePermissions.Update.Permission);
        Assert.False((await tree.AssignAsync(elsewhere.Id.Value, role, tree.South, includeSubtree: true)).IsError);
        TestCaller here = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.Update.Permission);

        ErrorOr<SetGatewayAddressCommandResponse> refused = await TrySetAddressAsync(profile, 0, "not hex", elsewhere, tree.North);
        ErrorOr<SetGatewayAddressCommandResponse> allowed = await TrySetAddressAsync(profile, 0, AddressA, here, tree.North);

        Assert.Equal(DeviceProfileErrorCodes.NotPermittedOnScope, Assert.Single(refused.Errors).Code);
        AssertSucceeded(allowed);
    }

    [Fact]
    public async Task Address_sent_at_an_old_version_is_a_conflict()
    {
        (Guid profile, Guid device) = await MeterUnderAsync(Guid.CreateVersion7());
        RowVersion old = await VersionAsync(profile);
        await LinkAsync(device, Guid.CreateVersion7(), t0.AddSeconds(1));

        ErrorOr<SetGatewayAddressCommandResponse> sent = await TrySetAddressAsync(profile, 0, AddressA, version: old);

        Assert.True(sent.IsError);
        Assert.NotEqual(ErrorType.Unexpected, sent.FirstError.Type);
        Assert.Null((await commands.LoadAsync(profile)).GatewayPhysicalAddress);
    }

    [Fact]
    public async Task Sync_copies_kind_and_gateway()
    {
        Registered world = await RegisteredMeterAsync();

        // As for rows that predate the events: a copy left with the column default, however new, and a link never written.
        await commands.ExecuteAsync(
            """
            UPDATE dc.device_model SET kind = 'meter', source_occurred_at_utc = now() + interval '1 hour' WHERE device_model_id = @model;
            UPDATE dc.device_profile SET gateway_device_id = NULL, gateway_source_at_utc = NULL WHERE device_id = @meter;
            """,
            ("model", world.GatewayModel),
            ("meter", world.Meter));

        await SyncAsync();

        Assert.Equal(DcDeviceKind.Gateway, (await copy.ReadModelAsync(world.GatewayModel))?.Kind);
        Assert.Equal(DcDeviceKind.Meter, (await copy.ReadModelAsync(world.MeterModel))?.Kind);
        Assert.Equal(world.Gateway, (await commands.LoadAsync(world.Profile)).GatewayDeviceId?.Value);
    }

    [Fact]
    public async Task Sync_opens_a_missing_profile_under_its_gateway()
    {
        Registered world = await RegisteredMeterAsync();
        await commands.ExecuteAsync("DELETE FROM dc.device_profile WHERE device_id = @meter;", ("meter", world.Meter));

        await SyncAsync();

        Assert.Equal(world.Gateway, (await commands.WaitForLiveProfileAsync(world.Meter)).GatewayDeviceId?.Value);
    }

    [Fact]
    public async Task Sync_clears_a_gateway_that_is_gone()
    {
        Registered world = await RegisteredMeterAsync();
        await SetAddressAsync(world.Profile, 0, AddressA);

        // Unregistered with the event lost.
        await commands.ExecuteAsync("UPDATE dm.device SET gateway_id = NULL WHERE id = @meter;", ("meter", world.Meter));

        await SyncAsync();

        DeviceProfile stored = await commands.LoadAsync(world.Profile);
        Assert.Null(stored.GatewayDeviceId);
        Assert.Null(stored.GatewayNetworkId);
        Assert.Null(stored.GatewayPhysicalAddress);
    }

    // DeviceManagement no longer names a deleted gateway (GatewayDeviceId is null), but the meter is still registered.
    [Fact]
    public async Task Sync_keeps_a_deleted_gateway_and_the_address()
    {
        Registered world = await RegisteredMeterAsync();
        await SetAddressAsync(world.Profile, 0, AddressA);
        await commands.ExecuteAsync("UPDATE dm.device SET deleted_at_utc = now(), deleted_by = created_by WHERE id = @gateway;", ("gateway", world.Gateway));

        await SyncAsync();

        DeviceProfile stored = await commands.LoadAsync(world.Profile);
        Assert.Equal(world.Gateway, stored.GatewayDeviceId?.Value);
        Assert.Equal(AddressA, stored.GatewayPhysicalAddress?.ToString());
    }

    // DeviceManagement's answer is older than the link the Connector holds: the meter moved after Sync read it.
    [Fact]
    public async Task Sync_keeps_a_newer_link_and_its_address()
    {
        Registered world = await RegisteredMeterAsync();
        var newer = Guid.CreateVersion7();
        await LinkAsync(world.Meter, newer, DateTime.UtcNow.AddHours(1));
        await SetAddressAsync(world.Profile, 0, AddressA);

        await SyncAsync();

        DeviceProfile stored = await commands.LoadAsync(world.Profile);
        Assert.Equal(newer, stored.GatewayDeviceId?.Value);
        Assert.Equal(AddressA, stored.GatewayPhysicalAddress?.ToString());
    }

    // The rename event carries no kind, so a copy it opened takes the kind from the late add, whose name is older.
    [Fact]
    public async Task Model_kind_is_taken_from_an_add_a_rename_overtook()
    {
        var model = Guid.CreateVersion7();
        var manufacturer = Guid.CreateVersion7();
        await copy.DeliverAsync("dm.device-model.renamed.v1", new DeviceModelRenamedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(1), model, manufacturer, "newer", "maker"));

        await copy.DeliverAsync("dm.device-model.added.v1", new DeviceModelAddedIntegrationEvent(
            Guid.CreateVersion7(), t0, model, manufacturer, "older", "maker", DeviceKindNames.Gateway));

        DcDeviceModel? stored = await copy.ReadModelAsync(model);
        Assert.Equal("newer", stored?.Name);
        Assert.Equal(DcDeviceKind.Gateway, stored?.Kind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Gateway")]
    [InlineData("relay")]
    public void Unknown_kind_is_an_error(string text)
        => Assert.Throws<ArgumentOutOfRangeException>(() => DcDeviceKindNames.Parse(text));

    [Fact]
    public void Physical_address_is_equal_by_its_bytes_and_prints_hex()
    {
        GatewayPhysicalAddress address = GatewayPhysicalAddress.FromHex("0a0b\t0C 01").Value;

        Assert.Equal(new GatewayPhysicalAddress([0x0A, 0x0B, 0x0C, 0x01]), address);
        Assert.Equal(new GatewayPhysicalAddress([0x0A, 0x0B, 0x0C, 0x01]).GetHashCode(), address.GetHashCode());
        Assert.NotEqual(new GatewayPhysicalAddress([0x0A]), address);
        Assert.Equal("0A0B0C01", address.ToString());
    }

    private static void AssertAddressTaken(ErrorOr<SetGatewayAddressCommandResponse> sent)
    {
        Assert.True(sent.IsError);
        Error error = Assert.Single(sent.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(SetGatewayAddressCommand.PhysicalAddressHex), error.Code);
        Assert.Contains(AddressA, error.Description, StringComparison.Ordinal);
    }

    private static void AssertSucceeded<T>(ErrorOr<T> result) =>
        Assert.False(result.IsError, result.IsError ? $"{result.FirstError.Code}: {result.FirstError.Description}" : string.Empty);

    private Task LinkAsync(Guid device, Guid? gateway, DateTime at) =>
        copy.DeliverAsync("dm.device.gateway-set.v1", new DeviceGatewaySetIntegrationEvent(Guid.CreateVersion7(), at, device, gateway));

    /// <summary>A profile Ready but for its address, on a DeviceManagement device linked to <paramref name="gateway"/> at <see cref="t0"/>.</summary>
    private async Task<(Guid Profile, Guid Device)> MeterUnderAsync(Guid gateway)
    {
        (Guid profile, Guid device) = await devices.ReadyProfileAsync();
        await LinkAsync(device, gateway, t0);

        return (profile, device);
    }

    private async Task SetAddressAsync(Guid profile, byte networkId, string hex) =>
        AssertSucceeded(await TrySetAddressAsync(profile, networkId, hex));

    /// <summary>Sends the command as a page would: at the version the profile has now, unless <paramref name="version"/> is given.</summary>
    private async Task<ErrorOr<SetGatewayAddressCommandResponse>> TrySetAddressAsync(
        Guid profile, byte networkId, string hex, IUserContext? caller = null, Guid? scopeId = null, RowVersion? version = null, IServiceProvider? services = null)
    {
        version ??= await VersionAsync(profile);
        using IServiceScope circuit = (services ?? factory.Services).CreateScope();

        if (caller is not null)
        {
            circuit.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        }

        if (scopeId is { } id)
        {
            circuit.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(id);
        }

        return (await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendVersionedAsync(new SetGatewayAddressCommand(new DeviceProfileId(profile), networkId, hex), version)).Then(sent => sent.Value);
    }

    private async Task<RowVersion> VersionAsync(Guid profile)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<Versioned<DeviceProfileQueryResponse>> loaded = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendVersionedAsync(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(profile)));
        AssertSucceeded(loaded);

        return loaded.Value.Version;
    }

    private async Task SyncAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        await DeviceCommunicationSync.RunSucceededAsync(factory.Services, scope.ServiceProvider.GetRequiredService<ISerginDispatcher>());
    }

    /// <summary>A meter registered under a gateway in DeviceManagement, once the Connector's profile of it says so.</summary>
    private async Task<Registered> RegisteredMeterAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        ManufacturerId manufacturer = await CatalogSeed.ManufacturerAsync(dispatcher, $"maker-{marker}");
        DeviceModelInternalId meterModel = await CatalogSeed.ModelAsync(dispatcher, manufacturer, $"meter-{marker}");
        ErrorOr<AddDeviceModelCommandResponse> gatewayModel = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new AddDeviceModelCommand(manufacturer, new DeviceModelName($"gateway-{marker}"), DeviceKind.Gateway));
        AssertSucceeded(gatewayModel);

        Guid gateway = await CatalogSeed.DeviceAsync(dispatcher, $"{marker}-gateway", new DeviceModelInternalId(gatewayModel.Value.Id));
        Guid meter = await CatalogSeed.DeviceAsync(dispatcher, $"{marker}-meter", meterModel);
        DeviceProfile profile = await commands.WaitForLiveProfileAsync(meter);

        ErrorOr<Versioned<DeviceQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetDeviceByIdQueryCommand(new DeviceIntenralId(meter)));
        AssertSucceeded(loaded);
        AssertSucceeded(await dispatcher.SendVersionedAsync(
            new RegisterDeviceUnderGatewayCommand(new DeviceIntenralId(meter), new DeviceIntenralId(gateway)), loaded.Value.Version));

        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        IOutboxRelaySource dm = factory.Services.GetServices<IOutboxRelaySource>().Single(source => source.Schema == "dm");

        while ((await commands.LoadAsync(profile.Id.Value)).GatewayDeviceId?.Value != gateway)
        {
            Assert.True(DateTime.UtcNow < deadline, "The link did not reach the Connector in time.");
            await dm.RelayOnceAsync(CancellationToken.None);
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }

        return new Registered(profile.Id.Value, meter, meterModel.Value, gateway, gatewayModel.Value.Id);
    }

    private sealed record Registered(Guid Profile, Guid Meter, Guid MeterModel, Guid Gateway, Guid GatewayModel);

    /// <summary>Runs the race before a save, after everything the request checked.</summary>
    private sealed class RacingUnitOfWork(IDeviceCommunicationUnitOfWork inner, Func<Task> race) : IDeviceCommunicationUnitOfWork
    {
        public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            await race();

            return await inner.SaveChangesAsync(cancellationToken);
        }

        public Task<bool> TrySaveSyncAsync(CancellationToken cancellationToken = default) => inner.TrySaveSyncAsync(cancellationToken);
    }
}
