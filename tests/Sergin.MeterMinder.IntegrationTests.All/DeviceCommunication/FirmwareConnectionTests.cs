using System.Security.Cryptography;
using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Delete;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.ClearFirmwareConnection;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetFirmwareConnection;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.Update;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.SetExpectedFirmware;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Add;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Events;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;
using DcFirmwareVersion = Sergin.MeterMinder.DeviceCommunication.Domain.Devices.FirmwareVersion;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The Connector's firmware side: the copy of DeviceManagement's versions and of each device's expected version (newest
/// source time wins, tombstones on removal), and the connection profile per firmware. One rule picks a device's connection
/// profile (own, else its expected firmware's override, else the model's, else the default); the listener reads it in C# and
/// the panels and lists in SQL, so each test asserts that all three agree. The firmware a meter reports never enters it.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class FirmwareConnectionTests(SerginWebApiFactory<Program> factory)
{
    private static readonly DateTime t0 = new(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);

    private readonly DeviceManagementCopyTests copy = new(factory);
    private readonly DeviceModelProfileCommandTests modelCommands = new(factory);
    private readonly DeviceProfileCommandTests deviceCommands = new(factory);

    [Fact]
    public async Task Precedence_own_then_firmware_then_model_then_default()
    {
        Connections connections = await CreateConnectionsAsync(withDefault: true);
        World world = await OpenWorldAsync(connections.Model);
        await AddFirmwareCopyAsync(world, world.Firmware, "1.2.3", t0);
        Device device = await OpenReadyDeviceAsync(world.Model, world.Firmware);

        // Own beats everything below it.
        await SetFirmwareConnectionAsync(world, connections.Firmware);
        await ChangeDeviceAsync(device, profile => profile.UseConnectionProfile(new ConnectionProfileId(connections.Own.Id)));
        await AssertAgreeAsync(device, connections.Own, ConnectionProfileSource.Own, firmwareVersion: null);

        // The device names none: its expected firmware's override.
        await ChangeDeviceAsync(device, profile => profile.UseConnectionProfile(null));
        await AssertAgreeAsync(device, connections.Firmware, ConnectionProfileSource.Firmware, firmwareVersion: "1.2.3");

        // The override is cleared: the model's.
        ErrorOr<Versioned<ClearFirmwareConnectionCommandResponse>> cleared = await SendToModelAsync(
            world, new ClearFirmwareConnectionCommand(world.ModelProfile, new FirmwareVersionReference(world.Firmware)));
        Assert.False(cleared.IsError, cleared.IsError ? cleared.FirstError.Description : string.Empty);
        await AssertAgreeAsync(device, connections.Model, ConnectionProfileSource.Model, firmwareVersion: null);

        // The model names none either: the default record.
        ErrorOr<Versioned<UpdateDeviceModelProfileCommandResponse>> updated = await SendToModelAsync(
            world, new UpdateDeviceModelProfileCommand(world.ModelProfile, DeviceStandardCode.Generic, ConnectionProfileId: null));
        Assert.False(updated.IsError, updated.IsError ? updated.FirstError.Description : string.Empty);
        await AssertAgreeAsync(device, connections.Default!, ConnectionProfileSource.Default, firmwareVersion: null);
    }

    [Fact]
    public async Task Reported_firmware_never_changes_effective_profile()
    {
        Connections connections = await CreateConnectionsAsync(withDefault: true);
        (Guid dmDevice, Guid model, Guid firmware) = await DeviceManagementDeviceAsync();
        await DeviceModelProfileCommandTests.WaitForModelProfileAsync(factory, model);
        await WaitForFirmwareCopyAsync(firmware);
        await SetFirmwareConnectionAsync(await ModelProfileIdAsync(model), firmware, connections.Firmware);
        DeviceProfile created = await deviceCommands.WaitForLiveProfileAsync(dmDevice);
        await WaitForExpectedFirmwareAsync(dmDevice, firmware);
        var device = new Device(created.Id, created.DeviceId);

        // The profile DM's events opened is Pending; give it a name, a title and keys so the listener can find it.
        var name = new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name());
        await ChangeDeviceAsync(device, profile =>
        {
            profile.Rename(name);
            profile.EnterSystemTitle(Fid2Standard.Derive(name));
            profile.SetKeys(NewKey(), NewKey(), NewKey(), model: null);
        });

        ResolvedConnection before = await ResolveAsync(device);
        Assert.Equal(ConnectionProfileSource.Firmware, before.Rule.Source);

        // The meter reports a version other than the expected one: DM keeps the text, the Connector's rule does not read it.
        await copy.DeliverAsync("dc.device.firmware-reported.v1", new DeviceFirmwareReportedIntegrationEvent(
            Guid.CreateVersion7(), DateTime.UtcNow, dmDevice, "9.9.9-reported", DateTime.UtcNow));

        ResolvedConnection after = await ResolveAsync(device);
        ErrorOr<DeviceQueryResponse> dm = await ReadDmDeviceAsync(dmDevice);
        Assert.Equal("9.9.9-reported", dm.Value.ReportedFirmware);
        Assert.Equal(before.Rule, after.Rule);
        Assert.Equal(before.Detail.EffectiveConnectionProfileId, after.Detail.EffectiveConnectionProfileId);
        Assert.Equal(before.Detail.ConnectionProfileSource, after.Detail.ConnectionProfileSource);
        Assert.Equal(connections.Firmware.Id, after.Rule.Id?.Value);
    }

    [Fact]
    public async Task Expected_firmware_not_copied_falls_through_to_model()
    {
        Connections connections = await CreateConnectionsAsync(withDefault: false);
        World world = await OpenWorldAsync(connections.Model);

        // The model already holds an override for the version; its copy has not arrived.
        await ChangeModelProfileAsync(world, model => model.SetFirmwareConnection(
            new FirmwareVersionReference(world.Firmware), new ConnectionProfileId(connections.Firmware.Id)));
        Device device = await OpenReadyDeviceAsync(world.Model, world.Firmware);

        ResolvedConnection missing = await AssertAgreeAsync(device, connections.Model, ConnectionProfileSource.Model, firmwareVersion: null);
        Assert.Equal(world.Firmware, missing.Detail.ExpectedFirmwareId);
        Assert.False(missing.Detail.ExpectedFirmwareCopied);
        Assert.Null(missing.Detail.ExpectedFirmwareVersion);

        // The copy arrives: the override applies, and the panel has the text.
        await AddFirmwareCopyAsync(world, world.Firmware, "2.0.1", t0);

        ResolvedConnection copied = await AssertAgreeAsync(device, connections.Firmware, ConnectionProfileSource.Firmware, firmwareVersion: "2.0.1");
        Assert.True(copied.Detail.ExpectedFirmwareCopied);
        Assert.Equal("2.0.1", copied.Detail.ExpectedFirmwareVersion);

        // No expected firmware is not "not copied".
        Device plain = await OpenReadyDeviceAsync(world.Model, expected: null);
        ResolvedConnection none = await AssertAgreeAsync(plain, connections.Model, ConnectionProfileSource.Model, firmwareVersion: null);
        Assert.Null(none.Detail.ExpectedFirmwareId);
        Assert.True(none.Detail.ExpectedFirmwareCopied);
    }

    [Fact]
    public async Task Override_for_removed_firmware_is_ignored_and_dropped()
    {
        Connections connections = await CreateConnectionsAsync(withDefault: false);
        World world = await OpenWorldAsync(connections.Model);
        await AddFirmwareCopyAsync(world, world.Firmware, "3.0", t0);
        await SetFirmwareConnectionAsync(world, connections.Firmware);
        Device device = await OpenReadyDeviceAsync(world.Model, world.Firmware);
        await AssertAgreeAsync(device, connections.Firmware, ConnectionProfileSource.Firmware, firmwareVersion: "3.0");

        await copy.DeliverAsync("dm.firmware-version.removed.v1", new FirmwareVersionRemovedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(5), world.Firmware, world.Model));

        // Dropped from the model profile, and the devices that expected it read as the model's.
        Assert.Empty((await LoadModelProfileAsync(world.Model)).FirmwareConnections);
        Assert.NotNull((await ReadFirmwareAsync(world.Firmware))?.RemovedAtUtc);
        await AssertAgreeAsync(device, connections.Model, ConnectionProfileSource.Model, firmwareVersion: null);

        // Even an override written for a tombstoned version (a race, or a hand-edited row) is ignored by every reader.
        await ChangeModelProfileAsync(world, model => model.SetFirmwareConnection(
            new FirmwareVersionReference(world.Firmware), new ConnectionProfileId(connections.Firmware.Id)));
        await AssertAgreeAsync(device, connections.Model, ConnectionProfileSource.Model, firmwareVersion: null);
    }

    [Fact]
    public async Task Out_of_order_events_newest_wins()
    {
        var model = Guid.CreateVersion7();
        var firmware = Guid.CreateVersion7();

        // Update before add: the add is older and changes nothing.
        await copy.DeliverAsync("dm.firmware-version.updated.v1", new FirmwareVersionUpdatedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(2), firmware, model, "2.0"));
        await copy.DeliverAsync("dm.firmware-version.added.v1", new FirmwareVersionAddedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(1), firmware, model, "1.0"));
        Assert.Equal("2.0", (await ReadFirmwareAsync(firmware))?.Version);

        // A remove overtaking its add leaves the tombstone; a later update does not bring the version back.
        var removedFirst = Guid.CreateVersion7();
        await copy.DeliverAsync("dm.firmware-version.removed.v1", new FirmwareVersionRemovedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(1), removedFirst, model));
        await copy.DeliverAsync("dm.firmware-version.added.v1", new FirmwareVersionAddedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(3), removedFirst, model, "late"));
        await copy.DeliverAsync("dm.firmware-version.updated.v1", new FirmwareVersionUpdatedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(4), removedFirst, model, "later"));
        DcFirmwareVersion? tombstone = await ReadFirmwareAsync(removedFirst);
        Assert.NotNull(tombstone?.RemovedAtUtc);
        Assert.NotEqual("later", tombstone.Version);

        // The expected firmware: create, set (newest), then older ones arriving late.
        var device = Guid.CreateVersion7();
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        await copy.DeliverAsync("dm.device.created.v1", new DeviceCreatedIntegrationEvent(
            Guid.CreateVersion7(), t0, device, $"device-{Guid.CreateVersion7()}", model, first));
        await copy.DeliverAsync("dm.device.expected-firmware-set.v1", new DeviceExpectedFirmwareSetIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(3), device, second));
        await copy.DeliverAsync("dm.device.expected-firmware-set.v1", new DeviceExpectedFirmwareSetIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(2), device, null));
        await copy.DeliverAsync("dm.device.updated.v1", new DeviceUpdatedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(1), device, "renamed", model, first));
        Assert.Equal(second, (await ReadProfileByDeviceAsync(device))?.ExpectedFirmwareId?.Value);

        // A newer update that clears it wins; an older set after it changes nothing.
        await copy.DeliverAsync("dm.device.updated.v1", new DeviceUpdatedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(5), device, "renamed", model, ExpectedFirmwareId: null));
        await copy.DeliverAsync("dm.device.expected-firmware-set.v1", new DeviceExpectedFirmwareSetIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(4), device, second));
        Assert.Null((await ReadProfileByDeviceAsync(device))?.ExpectedFirmwareId);
    }

    [Fact]
    public async Task Sync_copies_versions_and_expected_firmware()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await DeviceProfileCommandTests.CreateSettingsAsync(dispatcher, isDefault: true);
        (Guid dmDevice, Guid model, Guid firmware) = await DeviceManagementDeviceAsync();
        await deviceCommands.WaitForLiveProfileAsync(dmDevice);
        await WaitForExpectedFirmwareAsync(dmDevice, firmware);

        // Take what the events wrote away, as for rows that predate them.
        await deviceCommands.ExecuteAsync(
            """
            DELETE FROM dc.firmware_version WHERE firmware_version_id = @firmware;
            UPDATE dc.device_profile SET expected_firmware_id = NULL WHERE device_id = @device;
            """,
            ("firmware", firmware),
            ("device", dmDevice));
        Assert.Null(await ReadFirmwareAsync(firmware));
        Assert.Null((await ReadProfileByDeviceAsync(dmDevice))?.ExpectedFirmwareId);

        await DeviceCommunicationSync.RunSucceededAsync(factory.Services, dispatcher);

        DcFirmwareVersion? copied = await ReadFirmwareAsync(firmware);
        Assert.NotNull(copied);
        Assert.Equal(model, copied.DeviceModelId.Value);
        Assert.Equal("4.5.6", copied.Version);
        Assert.Equal(firmware, (await ReadProfileByDeviceAsync(dmDevice))?.ExpectedFirmwareId?.Value);

        // Once more with nothing to do: the run still ends well and changes nothing.
        await DeviceCommunicationSync.RunSucceededAsync(factory.Services, dispatcher);
        Assert.Equal(firmware, (await ReadProfileByDeviceAsync(dmDevice))?.ExpectedFirmwareId?.Value);
    }

    [Fact]
    public async Task Connection_profile_used_by_override_cannot_be_deleted()
    {
        Connections connections = await CreateConnectionsAsync(withDefault: false);
        World world = await OpenWorldAsync(connections.Model);
        await AddFirmwareCopyAsync(world, world.Firmware, "1.0", t0);
        await SetFirmwareConnectionAsync(world, connections.Firmware);

        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<Versioned<ConnectionProfileQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(connections.Firmware.Id)));
        ErrorOr<Versioned<DeleteConnectionProfileCommandResponse>> deleted = await dispatcher.SendVersionedAsync(
            new DeleteConnectionProfileCommand(new ConnectionProfileId(connections.Firmware.Id)), loaded.Value.Version);

        Assert.True(deleted.IsError);
        Error error = Assert.Single(deleted.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(DeleteConnectionProfileCommand.Id), error.Code);
        Assert.Contains(ConnectionProfileTexts.InUse.Default, error.Description, StringComparison.Ordinal);

        // Cleared, it goes.
        ErrorOr<Versioned<ClearFirmwareConnectionCommandResponse>> cleared = await SendToModelAsync(
            world, new ClearFirmwareConnectionCommand(world.ModelProfile, new FirmwareVersionReference(world.Firmware)));
        Assert.False(cleared.IsError, cleared.IsError ? cleared.FirstError.Description : string.Empty);
        ErrorOr<Versioned<DeleteConnectionProfileCommandResponse>> again = await dispatcher.SendVersionedAsync(
            new DeleteConnectionProfileCommand(new ConnectionProfileId(connections.Firmware.Id)), loaded.Value.Version);
        Assert.False(again.IsError, again.IsError ? again.FirstError.Description : string.Empty);
    }

    [Fact]
    public async Task Default_is_not_inherited_by_a_device_whose_firmware_has_an_override()
    {
        Connections connections = await CreateConnectionsAsync(withDefault: false);
        World world = await OpenWorldAsync(modelConnection: null);
        await AddFirmwareCopyAsync(world, world.Firmware, "1.0", t0);
        await SetFirmwareConnectionAsync(world, connections.Firmware);

        // Other tests leave device profiles that inherit the default; set them aside (a marked soft delete) while this one asks.
        await deviceCommands.ExecuteAsync(
            "UPDATE dc.device_profile SET deleted_at_utc = timestamp with time zone '2000-01-01 00:00:00+00', deleted_by = created_by WHERE deleted_at_utc IS NULL;");

        try
        {
            await OpenReadyDeviceAsync(world.Model, world.Firmware);

            using IServiceScope scope = factory.Services.CreateScope();
            IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();

            // The model names no connection profile, but this device's firmware does: it takes no default.
            Assert.False(await profiles.AnyInheritingTheDefaultConnectionProfileAsync());

            // A device on the same model that expects nothing does take the default.
            await OpenReadyDeviceAsync(world.Model, expected: null);
            Assert.True(await profiles.AnyInheritingTheDefaultConnectionProfileAsync());
        }
        finally
        {
            await deviceCommands.ExecuteAsync(
                "UPDATE dc.device_profile SET deleted_at_utc = NULL, deleted_by = NULL WHERE deleted_at_utc = timestamp with time zone '2000-01-01 00:00:00+00';");
        }
    }

    [Fact]
    public async Task Set_firmware_connection_for_other_models_firmware_is_refused()
    {
        Connections connections = await CreateConnectionsAsync(withDefault: false);
        World world = await OpenWorldAsync(connections.Model);
        World other = await OpenWorldAsync(connections.Model);
        await AddFirmwareCopyAsync(other, other.Firmware, "9.0", t0);
        var removed = Guid.CreateVersion7();
        await AddFirmwareCopyAsync(world, removed, "0.1", t0);
        await copy.DeliverAsync("dm.firmware-version.removed.v1", new FirmwareVersionRemovedIntegrationEvent(
            Guid.CreateVersion7(), t0.AddSeconds(1), removed, world.Model));

        foreach (Guid foreign in new[] { other.Firmware, removed, Guid.CreateVersion7() })
        {
            ErrorOr<Versioned<SetFirmwareConnectionCommandResponse>> sent = await SendToModelAsync(
                world,
                new SetFirmwareConnectionCommand(
                    world.ModelProfile, new FirmwareVersionReference(foreign), new ConnectionProfileId(connections.Firmware.Id)));

            Assert.True(sent.IsError);
            Error error = Assert.Single(sent.Errors);
            Assert.Equal(ErrorType.Validation, error.Type);
            Assert.Equal(nameof(SetFirmwareConnectionCommand.FirmwareVersionId), error.Code);
            Assert.Equal(DeviceModelProfileTexts.FirmwareNotOfModel.Default, error.Description);
        }

        Assert.Empty((await LoadModelProfileAsync(world.Model)).FirmwareConnections);
    }

    [Fact]
    public async Task Set_firmware_connection_with_an_empty_connection_profile_is_a_validation_error()
    {
        Connections connections = await CreateConnectionsAsync(withDefault: false);
        World world = await OpenWorldAsync(connections.Model);
        await AddFirmwareCopyAsync(world, world.Firmware, "1.0", t0);

        ErrorOr<Versioned<SetFirmwareConnectionCommandResponse>> sent = await SendToModelAsync(
            world,
            new SetFirmwareConnectionCommand(
                world.ModelProfile, new FirmwareVersionReference(world.Firmware), new ConnectionProfileId(Guid.Empty)));

        Assert.True(sent.IsError);
        Assert.All(sent.Errors, error =>
        {
            Assert.Equal(ErrorType.Validation, error.Type);
            Assert.Equal(nameof(SetFirmwareConnectionCommand.ConnectionProfileId), error.Code);
        });
        Assert.Empty((await LoadModelProfileAsync(world.Model)).FirmwareConnections);
    }

    [Fact]
    public async Task Set_firmware_connection_changing_the_connection_replaces_the_override()
    {
        Connections connections = await CreateConnectionsAsync(withDefault: false);
        World world = await OpenWorldAsync(connections.Model);
        await AddFirmwareCopyAsync(world, world.Firmware, "1.0", t0);

        await SetFirmwareConnectionAsync(world, connections.Firmware);
        await SetFirmwareConnectionAsync(world, connections.Own);

        FirmwareConnection held = Assert.Single((await LoadModelProfileAsync(world.Model)).FirmwareConnections);
        Assert.Equal(connections.Own.Id, held.ConnectionProfileId.Value);
        Assert.Equal(world.Firmware, held.FirmwareVersionId.Value);
    }

    private async Task<ErrorOr<DeviceQueryResponse>> ReadDmDeviceAsync(Guid dmDevice)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendAsync(new GetDeviceByIdQueryCommand(new Sergin.MeterMinder.DeviceManagement.Domain.Devices.DeviceIntenralId(dmDevice)));
    }

    // ---- the one rule, asked of the three readers -------------------------------------------------------------------------

    private sealed record ResolvedConnection(EffectiveConnection Rule, DeviceProfileQueryResponse Detail, GetDeviceProfileListItem Listed, ushort? ListenerSap);

    private async Task<ResolvedConnection> AssertAgreeAsync(
        Device device, Connection expected, ConnectionProfileSource source, string? firmwareVersion)
    {
        ResolvedConnection resolved = await ResolveAsync(device);

        // The rule in C#: what the listener follows.
        Assert.Equal(source, resolved.Rule.Source);
        if (source == ConnectionProfileSource.Default)
        {
            Assert.Null(resolved.Rule.Id);
        }
        else
        {
            Assert.Equal(expected.Id, resolved.Rule.Id?.Value);
        }

        // The SQL of the panel and the list: the same profile and source.
        ValueSource shown = source switch
        {
            ConnectionProfileSource.Own => ValueSource.Own,
            ConnectionProfileSource.Firmware => ValueSource.FromFirmware,
            ConnectionProfileSource.Model => ValueSource.FromModel,
            _ => ValueSource.Default,
        };
        Assert.Equal(expected.Id, resolved.Detail.EffectiveConnectionProfileId);
        Assert.Equal(shown, resolved.Detail.ConnectionProfileSource);
        Assert.Equal(firmwareVersion, resolved.Detail.ConnectionProfileFirmwareVersion);
        Assert.Equal(shown, resolved.Listed.ConnectionProfileSource);
        Assert.Equal(firmwareVersion, resolved.Listed.ConnectionProfileFirmwareVersion);
        Assert.Equal(expected.Name, resolved.Detail.ConnectionProfileName);
        Assert.Equal(expected.Name, resolved.Listed.ConnectionProfileName);

        // The listener: the endpoint carries that profile's client SAP.
        Assert.Equal(expected.Sap, resolved.ListenerSap);

        return resolved;
    }

    private async Task<ResolvedConnection> ResolveAsync(Device device)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IServiceProvider services = scope.ServiceProvider;
        DeviceProfile profile = await services.GetRequiredService<IDeviceProfileRepository>().GetAsync(device.Profile)
            ?? throw new InvalidOperationException("The device profile is gone.");
        DeviceModelProfile? model = profile.DeviceModelId is { } modelId
            ? await services.GetRequiredService<IDeviceModelProfileRepository>().GetByModelAsync(modelId)
            : null;
        DcFirmwareVersion? expected = profile.ExpectedFirmwareId is { } expectedId
            ? await services.GetRequiredService<IDeviceRepository>().GetFirmwareAsync(expectedId)
            : null;
        EffectiveConnection rule = profile.ResolveConnection(model, expected);

        Versioned<DeviceProfileQueryResponse>? detail =
            await services.GetRequiredService<IGetDeviceProfileQueryRepository>().GetDeviceProfileById(device.Profile);
        Assert.NotNull(detail);

        string term = profile.LogicalDeviceName!.Value;
        ListQueryResponse<GetDeviceProfileListItem> listed = await services.GetRequiredService<IGetDeviceProfileListQueryRepository>()
            .GetListAsync(new GetDeviceProfileListQueryCommand(Paggination.Create(10, 1), new Term(term)));
        GetDeviceProfileListItem item = Assert.Single(listed.Data);

        var directory = new EfDeviceDirectory(
            services.GetRequiredService<IServiceScopeFactory>(), TestStandards.Registry, Options.Create(new ConnectorListenerOptions()), NullLogger<EfDeviceDirectory>.Instance);
        DeviceEndpoint? endpoint = await directory.FindReadyAsync(profile.SystemTitle!.Value, CancellationToken.None);

        return new ResolvedConnection(rule, detail.Value, item, endpoint?.ClientSap);
    }

    // ---- setup --------------------------------------------------------------------------------------------------------------

    private sealed record Connection(Guid Id, ushort Sap, string Name);

    private sealed record Connections(Connection Own, Connection Firmware, Connection Model, Connection? Default);

    private sealed record World(Guid Model, DeviceModelProfileId ModelProfile, Guid Firmware);

    private sealed record Device(DeviceProfileId Profile, DeviceReference DeviceRef);

    private async Task<Connections> CreateConnectionsAsync(bool withDefault)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        int baseSap = RandomNumberGenerator.GetInt32(1000, 60000);
        Connection own = await CreateConnectionAsync(dispatcher, (ushort)baseSap, isDefault: false);
        Connection firmware = await CreateConnectionAsync(dispatcher, (ushort)(baseSap + 1), isDefault: false);
        Connection model = await CreateConnectionAsync(dispatcher, (ushort)(baseSap + 2), isDefault: false);
        Connection? fallback = withDefault ? await CreateConnectionAsync(dispatcher, (ushort)(baseSap + 3), isDefault: true) : null;

        return new Connections(own, firmware, model, fallback);
    }

    private static async Task<Connection> CreateConnectionAsync(ISerginDispatcher dispatcher, ushort sap, bool isDefault)
    {
        string name = $"profile-{Guid.CreateVersion7()}";
        ErrorOr<CreateConnectionProfileCommandResponse> created = await dispatcher.SendAsync(new CreateConnectionProfileCommand(
            new ConnectionProfileName(name), new ClientSap(sap), new ClientSystemTitle("SRGHES01"),
            new SecurityPolicy(3), new TimeoutSeconds(30), new MaxPduSize(1024), isDefault));
        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);

        return new Connection(created.Value.Id, sap, name);
    }

    /// <summary>A model profile on a model reference with no copy rows, naming <paramref name="modelConnection"/> when given.</summary>
    private async Task<World> OpenWorldAsync(Connection? modelConnection)
    {
        (Guid profile, Guid model) = await modelCommands.OpenModelAsync(DeviceStandardCode.Generic, encryption: null, authentication: null, master: null);
        var world = new World(model, new DeviceModelProfileId(profile), Guid.CreateVersion7());

        if (modelConnection is not null)
        {
            await ChangeModelProfileAsync(world, m => m.Update(DeviceStandardCode.Generic, new ConnectionProfileId(modelConnection.Id)));
        }

        return world;
    }

    private async Task AddFirmwareCopyAsync(World world, Guid firmware, string version, DateTime at)
        => await copy.DeliverAsync("dm.firmware-version.added.v1", new FirmwareVersionAddedIntegrationEvent(
            Guid.CreateVersion7(), at, firmware, world.Model, version));

    /// <summary>A Ready device profile on the model: its own keys and entered title, no connection profile of its own.</summary>
    private async Task<Device> OpenReadyDeviceAsync(Guid model, Guid? expected)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        var name = new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name());
        var profile = DeviceProfile.Open(
            new DeviceReference(Guid.CreateVersion7()),
            new DeviceModelReference(model),
            name,
            expected is { } id ? new FirmwareVersionReference(id) : null,
            t0);
        profile.EnterSystemTitle(Fid2Standard.Derive(name));
        profile.SetKeys(NewKey(), NewKey(), NewKey(), model: null);
        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

        return new Device(profile.Id, profile.DeviceId);
    }

    private async Task ChangeDeviceAsync(Device device, Action<DeviceProfile> change)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        DeviceProfile profile = await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetAsync(device.Profile)
            ?? throw new InvalidOperationException("The device profile is gone.");
        change(profile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private async Task ChangeModelProfileAsync(World world, Action<DeviceModelProfile> change)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        DeviceModelProfile profile = await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().GetAsync(world.ModelProfile)
            ?? throw new InvalidOperationException("The model profile is gone.");
        change(profile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private async Task SetFirmwareConnectionAsync(World world, Connection connection)
    {
        ErrorOr<Versioned<SetFirmwareConnectionCommandResponse>> sent = await SendToModelAsync(
            world,
            new SetFirmwareConnectionCommand(world.ModelProfile, new FirmwareVersionReference(world.Firmware), new ConnectionProfileId(connection.Id)));
        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
    }

    private Task SetFirmwareConnectionAsync(DeviceModelProfileId modelProfile, Guid firmware, Connection connection)
        => SetFirmwareConnectionAsync(new World(Guid.Empty, modelProfile, firmware), connection);

    private async Task<ErrorOr<Versioned<TResponse>>> SendToModelAsync<TResponse>(World world, ICommand<TResponse> command)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<Versioned<DeviceModelProfileQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetDeviceModelProfileByIdQueryCommand(world.ModelProfile));
        Assert.False(loaded.IsError, loaded.IsError ? loaded.FirstError.Description : string.Empty);

        return await dispatcher.SendVersionedAsync(command, loaded.Value.Version);
    }

    private async Task<DeviceModelProfileId> ModelProfileIdAsync(Guid model) => (await LoadModelProfileAsync(model)).Id;

    // A device created through DeviceManagement, on a model with a firmware version it is set to expect.
    private async Task<(Guid DmDevice, Guid Model, Guid Firmware)> DeviceManagementDeviceAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (Guid manufacturer, _, Guid model, _) = await DeviceProfileCommandTests.CreateNamedModelAsync(dispatcher);
        ErrorOr<AddFirmwareVersionCommandResponse> added = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer,
            new AddFirmwareVersionCommand(
                new ManufacturerId(manufacturer), new DeviceModelInternalId(model), new FirmwareVersionText("4.5.6"), null, null));
        Assert.False(added.IsError, added.IsError ? added.FirstError.Description : string.Empty);
        Guid device = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, $"device-{Guid.CreateVersion7()}");
        ErrorOr<SetDeviceExpectedFirmwareCommandResponse> set = await dispatcher.SendAtDeviceVersionAsync(
            device, new SetDeviceExpectedFirmwareCommand(new Sergin.MeterMinder.DeviceManagement.Domain.Devices.DeviceIntenralId(device), new FirmwareVersionId(added.Value.Id)));
        Assert.False(set.IsError, set.IsError ? set.FirstError.Description : string.Empty);

        return (device, model, added.Value.Id);
    }

    // The expected firmware's event travels with the others; relay until the profile holds it.
    private async Task WaitForExpectedFirmwareAsync(Guid dmDevice, Guid firmware)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);

        while ((await ReadProfileByDeviceAsync(dmDevice))?.ExpectedFirmwareId?.Value != firmware)
        {
            Assert.True(DateTime.UtcNow < deadline, "The expected firmware did not reach the Connector in time.");
            await deviceCommands.WaitForLiveProfileAsync(dmDevice);
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }
    }

    // Set refuses a version whose copy has not arrived: the model's copy and the firmware's travel as separate events, so the model
    // profile existing is no proof the version is copied (this test failed once in a full run for that reason).
    private async Task WaitForFirmwareCopyAsync(Guid firmware)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);

        while (await ReadFirmwareAsync(firmware) is null)
        {
            Assert.True(DateTime.UtcNow < deadline, "The firmware version did not reach the Connector in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }
    }

    // ---- reading ------------------------------------------------------------------------------------------------------------

    private async Task<DcFirmwareVersion?> ReadFirmwareAsync(Guid firmware)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceCommunicationDbContext context = scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>();

        return await context.Set<DcFirmwareVersion>().AsNoTracking()
            .SingleOrDefaultAsync(f => f.FirmwareVersionId == new FirmwareVersionReference(firmware));
    }

    private async Task<DeviceProfile?> ReadProfileByDeviceAsync(Guid device)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetByDeviceAsync(new DeviceReference(device));
    }

    private async Task<DeviceModelProfile> LoadModelProfileAsync(Guid model)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().GetByModelAsync(new DeviceModelReference(model))
            ?? throw new InvalidOperationException($"Model {model} has no live profile.");
    }

    private static DeviceKey NewKey() => new(RandomNumberGenerator.GetBytes(DeviceKey.Length));
}
